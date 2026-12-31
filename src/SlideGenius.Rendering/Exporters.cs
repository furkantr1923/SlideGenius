using SkiaSharp;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

public enum Quality { Screen, Standard, High }
public static class PdfExporter
{
    /// <summary>Vektör PDF üretir: yazılar seçilebilir, yazı tipleri gömülüdür.</summary>
    public static int Export(Presentation d, IReadOnlyList<Slide> slides, ImageCache img, string path, PageOptions o, Quality q, IProgress<double>? p = null, CancellationToken ct = default)
    {
        if (slides.Count == 0) throw new InvalidOperationException("Dışa aktarılacak slayt yok."); var ctx = new RenderContext { Doc = d, Images = img, ImageMax = q switch { Quality.Screen => 1280, Quality.Standard => 2200, _ => 6000 } }; var pc = new PageComposer(ctx, slides, o); var tmp = path + ".tmp";
        try
        {
            using (var fs = new SKFileWStream(tmp))
            {
                using var doc = SKDocument.CreatePdf(fs, new SKDocumentPdfMetadata { Title = d.Title, Author = d.Author, Creator = "SlideGenius", Producer = "SlideGenius (Skia/PDF)", Creation = DateTime.Now, Modified = DateTime.Now, RasterDpi = q switch { Quality.Screen => 110, Quality.Standard => 170, _ => 300 }, EncodingQuality = q switch { Quality.Screen => 75, Quality.Standard => 88, _ => 96 } });
                var (w, h) = pc.PageSize; for (int i = 0; i < pc.PageCount; i++) { ct.ThrowIfCancellationRequested(); var c = doc.BeginPage((float)w, (float)h); pc.DrawPage(c, i); doc.EndPage(); p?.Report((i + 1.0) / pc.PageCount); } doc.Close();
            }
            File.Move(tmp, path, true); return pc.PageCount;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
public static class ImageExporter
{
    public static List<string> Export(Presentation d, IReadOnlyList<Slide> slides, ImageCache img, string folder, string baseName, bool jpg, int width, int quality = 92, bool transparent = false, IProgress<double>? p = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder); var r = new SlideRenderer(new RenderContext { Doc = d, Images = img, ImageMax = Math.Max(width, ImageCache.ScreenMax) }); var l = new List<string>(); int dig = Math.Max(2, d.Slides.Count.ToString().Length);
        foreach (var s in slides)
        {
            ct.ThrowIfCancellationRequested(); int n = d.Slides.IndexOf(s) + 1; var path = Path.Combine(folder, slides.Count == 1 ? $"{baseName}.{(jpg ? "jpg" : "png")}" : $"{baseName}-{n.ToString().PadLeft(dig, '0')}.{(jpg ? "jpg" : "png")}");
            using var b = r.Render(s, width, null, transparent && !jpg); using var data = b.Encode(jpg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, quality); using (var f = File.Create(path)) data.SaveTo(f); l.Add(path); p?.Report(l.Count / (double)slides.Count);
        }
        return l;
    }
}
