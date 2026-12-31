using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;
using SlideGenius.Core.Model;

namespace SlideGenius.Pptx;

public sealed record VerifyItem(string Name, bool Ok, string Detail);
/// <summary>Yazılan PPTX'i yeniden açıp yapısını ve içeriğini kaynak sunumla karşılaştırır.</summary>
public static class PptxVerifier
{
    public static List<VerifyItem> Verify(string path, Presentation src, ExportReport rep, HashSet<string>? only = null)
    {
        var l = new List<VerifyItem>(); PresentationDocument doc;
        try { doc = PresentationDocument.Open(path, false); } catch (Exception e) { return [new("Dosya açılıyor", false, e.Message)]; }
        using (doc)
        {
            l.Add(new("Dosya açılıyor", true, "Paket okundu"));
            var errs = new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(doc).Take(20).ToList(); l.Add(new("Open XML yapısı", errs.Count == 0, errs.Count == 0 ? "Şema hatası yok" : string.Join("\n", errs.Select(e => $"{e.Part?.Uri}: {e.Description} [{e.Path?.XPath}]"))));
            var slides = src.Slides.Where(s => only == null || only.Contains(s.Id)).ToList(); var pp = doc.PresentationPart!; var parts = pp.Presentation!.SlideIdList!.Elements<P.SlideId>().Select(i => (SlidePart)pp.GetPartById(i.RelationshipId!)).ToList();
            l.Add(new("Slayt sayısı", parts.Count == slides.Count, $"{parts.Count} / {slides.Count}")); int miss = 0, total = 0; var ex = new List<string>();
            for (int i = 0; i < Math.Min(parts.Count, slides.Count); i++)
            {
                var t = Norm(string.Concat(parts[i].Slide!.Descendants<A.Text>().Select(x => x.Text))); foreach (var b in slides[i].Elements.SelectMany(e => e.TextBodies())) foreach (var p in b.Paragraphs) { var q = Norm(p.Text); if (q.Length == 0) continue; total++; if (!t.Contains(q)) { miss++; ex.Add($"Slayt {i + 1}: {p.Text}"); } }
            }
            l.Add(new("Metinler", miss == 0, miss == 0 ? $"{total} paragraf eksiksiz" : $"{miss} paragraf eksik: " + string.Join("; ", ex.Take(3))));
            int bad = 0, rel = 0; foreach (var p in parts) { foreach (var id in p.Slide!.Descendants<A.Blip>().Select(b => b.Embed?.Value).Where(v => !string.IsNullOrEmpty(v))) { rel++; if (!p.TryGetPartById(id!, out _)) bad++; } foreach (var r in p.DataPartReferenceRelationships) { rel++; using var s = r.DataPart.GetStream(); if (s.Length == 0) bad++; } }
            l.Add(new("Medya ilişkileri", bad == 0, $"{rel} ilişki, {bad} kopuk")); int an = parts.Sum(p => p.Slide!.Descendants<P.CommonTimeNode>().Count(c => c.PresetClass != null && c.PresetClass.Value != P.TimeNodePresetClassValues.MediaCall));
            l.Add(new("Animasyonlar", an == rep.Animations, rep.ExpectedAnimations == rep.Animations ? $"{an} animasyon yazıldı" : $"{an} yazıldı, {rep.ExpectedAnimations - rep.Animations} efektin PowerPoint karşılığı yok")); int tr = parts.Count(p => HasTransition(p)); l.Add(new("Geçişler", tr >= rep.Transitions, $"{rep.Transitions} geçiş"));
            int tb = parts.Sum(p => p.Slide!.Descendants<A.Table>().Count()), ch = parts.Sum(p => p.ChartParts.Count()); l.Add(new("Tablo ve grafikler", tb == rep.Tables && ch == rep.Charts, $"{tb} düzenlenebilir tablo, {ch} düzenlenebilir grafik"));
        }
        return l;
    }
    static bool HasTransition(SlidePart p) { using var s = p.GetStream(); using var r = new StreamReader(s); return r.ReadToEnd().Contains("<p:transition"); }
    static string Norm(string s) => Regex.Replace(s, @"\s+", "");
}
