using System.Text.Json;
using System.Text.RegularExpressions;
using SlideGenius.Core.Diagrams;
using SlideGenius.Core.Model;
using SlideGenius.Design;

namespace SlideGenius.Ai;

public sealed class OutlineSlide { public string Title { get; set; } = ""; /// <summary>maddeler, kartlar, surec, zaman, karsilastirma, alinti, bolum, rakamlar</summary>
    public string Type { get; set; } = "maddeler"; public List<string> Points { get; set; } = []; public string Notes { get; set; } = ""; public string Image { get; set; } = ""; public string Source { get; set; } = ""; }
public sealed class Outline { public string Title { get; set; } = ""; public string Subtitle { get; set; } = ""; public List<OutlineSlide> Slides { get; set; } = []; public bool FromAi { get; set; } }
public sealed record Brief(string Topic, string Audience, string Purpose, int Slides, string Tone = "Sade");

/// <summary>Taslağı gerçek, düzenlenebilir slaytlara çevirir.</summary>
public static class OutlineBuilder
{
    static readonly string[] Icons = ["target", "lightbulb", "users", "chart-column", "rocket", "shield", "clock", "star"];
    static (string H, string B) Split(string s) { int i = s.IndexOf(": "); if (i is > 0 and < 48) return (s[..i], s[(i + 2)..]); var w = s.Split(' '); return w.Length <= 5 ? (s, "") : (string.Join(' ', w.Take(3)) + "…", s); }
    public static Presentation Build(Outline o, string themeId, Func<Presentation, string, string?> image)
    {
        var p = new Presentation { Title = o.Title, Theme = ThemeCatalog.Get(themeId) }; var d = new Deck(p, n => image(p, n)) { K = new Kit { Card = p.Theme.IsDark ? CardStyle.Fill : CardStyle.Shadow, Radius = 14, Deco = (k, s, n) => s.Elements.Add(El.Box(0, 0, 10, 540, "accent1")) } };
        var c = d.Add("Kapak", Fill.Gradient("accent1", "accent1-35", 35)); c.Elements.Add(El.Oval(640, -90, 460, 460, "#FFFFFF@8")); c.Elements.Add(El.Oval(770, 250, 300, 300, "accent3@45")); c.Elements.Add(d.Title(o.Title, 64, 150, 640, 170, 48, "#FFFFFF", v: VAlign.Bottom, line: 1.04)); c.Elements.Add(d.Sub(o.Subtitle, 64, 336, 600, 70, 20, "#FFFFFF@85")); Deck.Animate(c);
        foreach (var x in o.Slides)
        {
            var pts = x.Points.Where(q => q.Trim().Length > 0).Select(q => q.Trim()).Take(9).ToList(); Slide s; switch (x.Type)
            {
                case "bolum": s = d.Section((o.Slides.Where(q => q.Type == "bolum").ToList().IndexOf(x) + 1).ToString(), x.Title, pts.FirstOrDefault() ?? "", Fill.Solid("accent1"), "#FFFFFF"); break;
                case "alinti" when pts.Count > 0: s = d.Quote(pts[0], pts.ElementAtOrDefault(1) ?? x.Title); break;
                case "kartlar" when pts.Count is >= 2 and <= 6: s = d.Cards(x.Title, pts.Select((q, i) => { var (h, b) = Split(q); return (Icons[i % Icons.Length], h, b); }).ToArray()); break;
                case "rakamlar" when pts.Count is >= 2 and <= 4 && pts.All(q => q.Contains(": ")): s = d.Stats(x.Title, "", pts.Select(q => Split(q)).ToArray()); break;
                case "surec" when pts.Count is >= 2 and <= 6: s = d.Diagram(x.Title, "process", null, pts.Select(q => { var (h, b) = Split(q); return new DiagramItem(h, b); }).ToArray()); break;
                case "zaman" when pts.Count is >= 2 and <= 7: s = d.Diagram(x.Title, "timeline", null, pts.Select(q => { var (h, b) = Split(q); return new DiagramItem(h, b); }).ToArray()); break;
                case "karsilastirma" when pts.Count is 2 or 3: s = d.Diagram(x.Title, "compare", null, pts.Select(q => { var (h, b) = Split(q); return new DiagramItem(h, b.Replace("; ", " / ")); }).ToArray()); break;
                default: var (sl, r) = d.Page(x.Title); var bl = El.Bullets(pts.DefaultIfEmpty(""), r.X, r.Y, r.W, r.H, El.St(pts.Sum(q => q.Length) > 420 ? 17 : 21), "accent1", 12, line: 1.12); bl.Text.AutoFit = AutoFitMode.Shrink; sl.Elements.Add(bl); s = sl; break;
            }
            s.Name = x.Title; s.Notes = string.Join("\n\n", new[] { x.Notes, x.Image.Length > 0 ? "Görsel fikri: " + x.Image : "", x.Source.Length > 0 ? "Kaynak: " + x.Source : o.FromAi ? "Not: Bu slayttaki bilgiler yapay zekâ taslağıdır, kaynağı doğrulanmadı." : "" }.Where(q => q.Length > 0));
        }
        return p;
    }
    /// <summary>Modelin JSON yanıtını çözer; kod çiti ve fazlalık varsa ayıklar.</summary>
    public static Outline Parse(string t)
    {
        var m = Regex.Match(t, @"\{.*\}", RegexOptions.Singleline); if (!m.Success) throw new AiException("Yanıt beklenen biçimde değil. Yeniden dene."); try { var o = JsonSerializer.Deserialize<Outline>(m.Value, Json.Options) ?? throw new JsonException(); if (o.Slides.Count == 0) throw new JsonException(); o.FromAi = true; return o; } catch (JsonException) { throw new AiException("Yanıt beklenen biçimde değil. Yeniden dene."); }
    }
}
