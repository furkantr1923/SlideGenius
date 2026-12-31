using SlideGenius.Core.Model;
using static SlideGenius.Core.Model.El;

namespace SlideGenius.Design;

public sealed record SlideLayout(string Id, string Name, Action<Slide, Theme> Build);
/// <summary>Yeni slayt düzenleri; yer tutucuları temanın yazı tipi ve boyutunu kullanır.</summary>
public static class LayoutCatalog
{
    static ShapeElement T(Theme t, double x, double y, double w, double h, string prompt = "Başlık ekle", double k = 1, HAlign a = HAlign.Left, VAlign v = VAlign.Middle) => Ph(Text("", x, y, w, h, St(t.TitleSize * k, "text", t.TitleBold, "+h"), a, v, TextRole.Title, fit: AutoFitMode.Shrink), prompt);
    static ShapeElement S(Theme t, double x, double y, double w, double h, string prompt = "Alt başlık ekle", HAlign a = HAlign.Left) => Ph(Text("", x, y, w, h, St(t.SubtitleSize, "text2"), a, role: TextRole.Subtitle, line: 1.1, fit: AutoFitMode.Shrink), prompt);
    static ShapeElement B(Theme t, double x, double y, double w, double h, string prompt = "Metin ekle", bool bullets = true) { var b = Ph(Text("", x, y, w, h, St(t.BodySize), role: TextRole.Body, line: 1.1, after: 8, fit: AutoFitMode.Shrink), prompt); if (bullets) { b.Text.Paragraphs[0].Bullet = BulletKind.Char; b.Text.Paragraphs[0].BulletColor = "accent1"; } return b; }
    static ShapeElement Ph(ShapeElement e, string p) { e.Prompt = p; return e; }
    static ShapeElement Pic(double x, double y, double w, double h) { var s = Box(x, y, w, h, "bg2", 8); s.Name = "Görsel alanı"; s.Prompt = "Görseli buraya sürükle"; s.Text = Text("", 0, 0, 1, 1, St(14, "text2"), HAlign.Center, VAlign.Middle).Text; return s; }
    public static readonly SlideLayout[] All =
    [
        new("baslik", "Başlık slaydı", (s, t) => { s.Elements.Add(T(t, 80, 170, 800, 120, k: 1.4, a: HAlign.Center, v: VAlign.Bottom)); s.Elements.Add(S(t, 80, 306, 800, 60, a: HAlign.Center)); }),
        new("icerik", "Başlık ve içerik", (s, t) => { s.Elements.Add(T(t, 56, 40, 848, 60)); s.Elements.Add(B(t, 56, 130, 848, 350)); }),
        new("iki-sutun", "İki sütun", (s, t) => { s.Elements.Add(T(t, 56, 40, 848, 60)); s.Elements.Add(B(t, 56, 130, 404, 350)); s.Elements.Add(B(t, 500, 130, 404, 350)); }),
        new("karsilastirma", "Karşılaştırma", (s, t) => { s.Elements.Add(T(t, 56, 40, 848, 60)); for (int i = 0; i < 2; i++) { double x = 56 + i * 444; s.Elements.Add(Box(x, 126, 404, 5, "accent" + (i + 1))); var h = Ph(Text("", x, 142, 404, 34, St(20, "accent" + (i + 1), true, "+h"), anchor: VAlign.Middle), "Başlık"); s.Elements.Add(h); s.Elements.Add(B(t, x, 190, 404, 290)); } }),
        new("gorsel-sag", "Metin ve görsel", (s, t) => { s.Elements.Add(T(t, 56, 60, 440, 90, v: VAlign.Bottom)); s.Elements.Add(B(t, 56, 170, 440, 310)); s.Elements.Add(Pic(540, 0, 420, 540)); }),
        new("gorsel-sol", "Görsel ve metin", (s, t) => { s.Elements.Add(Pic(0, 0, 420, 540)); s.Elements.Add(T(t, 468, 60, 436, 90, v: VAlign.Bottom)); s.Elements.Add(B(t, 468, 170, 436, 310)); }),
        new("bolum", "Bölüm başlığı", (s, t) => { s.Background = Fill.Solid("accent1"); var h = T(t, 80, 190, 800, 110, "Bölüm adı", 1.3, v: VAlign.Bottom); h.Text.ApplyStyle(x => x with { Color = "#FFFFFF" }); s.Elements.Add(h); var b = S(t, 80, 312, 800, 60, "Kısa açıklama"); b.Text.ApplyStyle(x => x with { Color = "#FFFFFF@80" }); s.Elements.Add(b); }),
        new("uc-kart", "Üç kart", (s, t) => { s.Elements.Add(T(t, 56, 40, 848, 60)); for (int i = 0; i < 3; i++) { double x = 56 + i * 290; s.Elements.Add(Box(x, 140, 268, 300, "bg2", 12)); s.Elements.Add(Icon(new[] { "star", "target", "rocket" }[i], x + 22, 162, 36, "accent" + (i + 1))); s.Elements.Add(Ph(Text("", x + 22, 214, 224, 32, St(19, "text", true, "+h"), anchor: VAlign.Middle, fit: AutoFitMode.Shrink), "Başlık")); s.Elements.Add(Ph(Text("", x + 22, 254, 224, 166, St(15, "text2"), line: 1.15, fit: AutoFitMode.Shrink), "Açıklama")); } }),
        new("buyuk-sayi", "Büyük sayı", (s, t) => { s.Elements.Add(Ph(Text("", 80, 120, 800, 170, St(120, "accent1", true, "+h"), HAlign.Center, VAlign.Middle, TextRole.Title, fit: AutoFitMode.Shrink), "%00")); s.Elements.Add(S(t, 160, 306, 640, 80, "Bu sayı ne anlatıyor?", HAlign.Center)); }),
        new("alinti", "Alıntı", (s, t) => { s.Elements.Add(Text("“", 80, 40, 120, 170, St(130, "accent1", true, "Playfair Display"))); s.Elements.Add(T(t, 100, 180, 760, 170, "Alıntıyı yaz", .95)); s.Elements.Add(S(t, 100, 370, 760, 34, "Söyleyen kişi")); }),
        new("yalniz-baslik", "Yalnız başlık", (s, t) => s.Elements.Add(T(t, 56, 40, 848, 60))),
        new("bos", "Boş", (s, t) => { }),
    ];
    public static Slide Create(string id, Presentation p)
    {
        var l = All.FirstOrDefault(x => x.Id == id) ?? All[1]; var s = new Slide { LayoutId = l.Id }; l.Build(s, p.Theme); Scale(s, p); return s;
    }
    static void Scale(Slide s, Presentation p) { if (p.Width == 960 && p.Height == 540) return; double kx = p.Width / 960, ky = p.Height / 540, k = Math.Min(kx, ky); foreach (var e in s.Elements) { e.SetBounds(new(e.X * kx, e.Y * ky, e.W * kx, e.H * ky)); e.ScaleContent(k); } }
}
