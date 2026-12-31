using SlideGenius.Core.Diagrams;
using SlideGenius.Core.Model;
using static SlideGenius.Core.Model.El;

namespace SlideGenius.Design;

public enum TitleMode { Top, Left, Center, Band }
public enum CardStyle { Fill, Line, Bar, Shadow, Plain, Number }
/// <summary>Bir şablonun iç slaytlarına kişilik veren kurallar.</summary>
public sealed class Kit
{
    public TitleMode Title = TitleMode.Top; public CardStyle Card = CardStyle.Fill; public double Radius = 10, TitleSize = 32, Margin = 56; public ColorRef TitleColor = "text"; public HAlign Align = HAlign.Left;
    /// <summary>Slayt zeminini ve süslemelerini çizer (arkaya eklenir).</summary>
    public Action<Deck, Slide, int>? Deco; public Fill? Background; public bool Caps; public ColorRef Accent = "accent1"; public string Table = "modern"; public double BodySize = 16; public TransitionKind Transition = TransitionKind.Fade;
}

/// <summary>Şablon slaytlarını 960x540 tuvalde kuran yardımcı.</summary>
public sealed class Deck(Presentation p, Func<string, string?> image)
{
    public Presentation P { get; } = p; public Kit K = new(); public Theme Th => P.Theme; int _n;
    static readonly System.Globalization.CultureInfo Tr = new("tr-TR");
    public string? Img(string name) => image(name);
    ColorRef On(ColorRef c) => ColorMath.Contrast(c.Resolve(Th) & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? "#FFFFFF" : "#12151C";

    public Slide Add(string name, Fill? bg = null) { var s = new Slide { Name = name, Background = bg }; s.Transition.Kind = K.Transition; P.Slides.Add(s); return s; }
    public Slide Notes(Slide s, string n) { s.Notes = n; return s; }
    public ShapeElement Title(string t, double x, double y, double w, double h, double size, ColorRef? c = null, HAlign a = HAlign.Left, VAlign v = VAlign.Top, double line = 1, string font = "+h", bool? bold = null, double spacing = 0) => Text(K.Caps ? t.ToUpper(Tr) : t, x, y, w, h, St(size, c ?? "text", bold ?? Th.TitleBold, font, spacing: spacing), a, v, TextRole.Title, line, fit: AutoFitMode.Shrink);
    public ShapeElement Sub(string t, double x, double y, double w, double h, double size, ColorRef? c = null, HAlign a = HAlign.Left, VAlign v = VAlign.Top) => Text(t, x, y, w, h, St(size, c ?? "text2"), a, v, TextRole.Subtitle, 1.15, fit: AutoFitMode.Shrink);
    public ShapeElement Label(string t, double x, double y, double w, double size, ColorRef c, HAlign a = HAlign.Left, double spacing = 0, bool bold = true, double h = 0) => Text(t, x, y, w, h > 0 ? h : size * 1.7, St(size, c, bold, spacing: spacing), a, VAlign.Middle);
    public ImageElement? Picture(string name, double x, double y, double w, double h, string mask = "rect", double? adj = null) { var id = Img(name); if (id == null) return null; var i = new ImageElement { MediaId = id, X = x, Y = y, W = w, H = h, Mask = mask, MaskAdjust = adj is { } a ? new() { ["adj"] = a } : null, Name = "Görsel" }; i.CropToFill(1600, 900); return i; }

    /// <summary>İç slayt: zemin, süsleme, başlık. Dönen alan içerik içindir.</summary>
    public (Slide S, Rect R) Page(string title, string? kicker = null)
    {
        var s = Add(title, K.Background?.Clone()); K.Deco?.Invoke(this, s, ++_n); double m = K.Margin, W = 960, H = 540; Rect r;
        switch (K.Title)
        {
            case TitleMode.Left:
                if (kicker != null) s.Elements.Add(Label(kicker, m, 70, 230, 11, K.Accent, spacing: 1.2)); s.Elements.Add(Title(title, m, 92, 236, 250, K.TitleSize, K.TitleColor, line: 1.02)); r = new(m + 272, 72, W - m - (m + 272), H - 132); break;
            case TitleMode.Center:
                if (kicker != null) s.Elements.Add(Label(kicker, m, 40, W - 2 * m, 11, K.Accent, HAlign.Center, 1.2)); s.Elements.Add(Title(title, m + 60, 58, W - 2 * m - 120, 56, K.TitleSize, K.TitleColor, HAlign.Center, VAlign.Middle)); r = new(m, 142, W - 2 * m, H - 142 - 56); break;
            case TitleMode.Band:
                s.Elements.Add(Title(title, m, 0, W - 2 * m - 120, 92, K.TitleSize, K.TitleColor, v: VAlign.Middle)); if (kicker != null) s.Elements.Add(Label(kicker, W - m - 160, 0, 160, 11, K.TitleColor.WithAlpha(75), HAlign.Right, h: 92)); r = new(m, 128, W - 2 * m, H - 128 - 52); break;
            default:
                double y = 44; if (kicker != null) { s.Elements.Add(Label(kicker, m, y - 6, 500, 11, K.Accent, spacing: 1.2)); y += 14; } s.Elements.Add(Title(title, m, y, W - 2 * m, 52, K.TitleSize, K.TitleColor, K.Align, VAlign.Middle)); r = new(m, 140, W - 2 * m, H - 140 - 52); break;
        }
        return (s, r);
    }
    void CardBox(Slide s, Rect r, int i, out Rect inner, out ColorRef fg, out ColorRef fg2)
    {
        ColorRef ac = "accent" + (i % 6 + 1); fg = "text"; fg2 = "text2"; double p = 20; inner = new(r.X + p, r.Y + p, r.W - 2 * p, r.H - 2 * p);
        switch (K.Card)
        {
            case CardStyle.Fill: s.Elements.Add(Box(r.X, r.Y, r.W, r.H, "bg2", K.Radius)); break;
            case CardStyle.Line: s.Elements.Add(Box(r.X, r.Y, r.W, r.H, "bg", K.Radius, stroke: new("text2@35", 1))); break;
            case CardStyle.Bar: s.Elements.Add(Box(r.X, r.Y, r.W, 5, ac)); inner = new(r.X, r.Y + 24, r.W - 8, r.H - 24); break;
            case CardStyle.Shadow: s.Elements.Add(Box(r.X, r.Y, r.W, r.H, Th.IsDark ? "bg2" : "bg", K.Radius, Shadow.Soft)); break;
            case CardStyle.Number: s.Elements.Add(Line(r.X, r.Y, r.R, r.Y, "text", 1.25)); s.Elements.Add(Label((i + 1).ToString("00"), r.X, r.Y + 8, 60, 13, K.Accent)); inner = new(r.X, r.Y + 40, r.W - 10, r.H - 40); break;
            default: inner = new(r.X, r.Y + 4, r.W - 10, r.H - 8); break;
        }
    }
    static Rect[] Grid(Rect r, int n, int cols, double gap) { int rows = (n + cols - 1) / cols; double w = (r.W - gap * (cols - 1)) / cols, h = (r.H - gap * (rows - 1)) / rows; return Enumerable.Range(0, n).Select(i => new Rect(r.X + i % cols * (w + gap), r.Y + i / cols * (h + gap), w, h)).ToArray(); }

    public Slide Agenda(string title, params string[] items)
    {
        var (s, r) = Page(title, "İÇİNDEKİLER"); int cols = K.Title == TitleMode.Left ? 1 : items.Length > 4 ? 2 : 1; double gap = 14, rh = Math.Min(62, (r.H - gap) / Math.Ceiling(items.Length / (double)cols)), w = (r.W - (cols - 1) * 48) / cols;
        for (int i = 0; i < items.Length; i++) { int per = (int)Math.Ceiling(items.Length / (double)cols); double x = r.X + i / per * (w + 48), y = r.Y + i % per * rh; s.Elements.Add(Text((i + 1).ToString("00"), x, y, 54, rh, St(24, K.Accent, true, "+h"), anchor: VAlign.Middle)); s.Elements.Add(Text(items[i], x + 60, y, w - 60, rh, St(18), anchor: VAlign.Middle, fit: AutoFitMode.Shrink)); if (i % per < per - 1) s.Elements.Add(Line(x, y + rh, x + w, y + rh, "text2@28", .75)); }
        return s;
    }
    public Slide Cards(string title, params (string Icon, string Head, string Body)[] c) => Cards(title, null, c);
    public Slide Cards(string title, string? kicker, params (string Icon, string Head, string Body)[] c)
    {
        var (s, r) = Page(title, kicker); int cols = K.Title == TitleMode.Left ? (c.Length > 2 ? 2 : 1) : c.Length is 4 or > 6 ? (K.Card is CardStyle.Bar or CardStyle.Number ? 4 : 2) : Math.Min(3, c.Length); if (c.Length <= cols && K.Title != TitleMode.Left) { double mh = K.Card is CardStyle.Bar or CardStyle.Number or CardStyle.Plain ? 260 : 250; r = new(r.X, r.Y + Math.Max(0, (r.H - mh) * .3), r.W, Math.Min(r.H, mh)); } var g = Grid(r, c.Length, cols, K.Card is CardStyle.Bar or CardStyle.Number ? 28 : 18);
        for (int i = 0; i < c.Length; i++)
        {
            var cell = g[i]; bool wide = cell.W > cell.H * 1.9; CardBox(s, cell, i, out var n, out var fg, out var fg2); ColorRef ac = "accent" + (i % 6 + 1); double fs = Math.Clamp(n.W / 11, 15, 22);
            if (wide) { s.Elements.Add(Box(n.X, n.Center.Y - 24, 48, 48, ac.WithAlpha(16), Math.Min(24, K.Radius + 4))); s.Elements.Add(Icon(c[i].Icon, n.X + 12, n.Center.Y - 12, 24, ac)); var t = Text(c[i].Head, n.X + 64, n.Y, n.W - 64, n.H, St(Math.Clamp(n.W / 17, 15, 20), fg, true, "+h"), anchor: VAlign.Middle, fit: AutoFitMode.Shrink); t.Text.Paragraphs.Add(new() { SpaceBefore = 3, LineSpacing = 1.12, Runs = [new(c[i].Body, St(Math.Clamp(n.W / 24, 13, 16), fg2))] }); s.Elements.Add(t); }
            else
            {
                double y = n.Y; if (K.Card != CardStyle.Number) { s.Elements.Add(Icon(c[i].Icon, n.X, y, 38, ac)); y += 56; } s.Elements.Add(Text(c[i].Head, n.X, y, n.W, fs * 2.7, St(fs, fg, true, "+h"), line: 1.02, fit: AutoFitMode.Shrink)); double hh = c[i].Head.Length * fs * .58 > n.W ? fs * 2.7 : fs * 1.6;
                s.Elements.Add(Text(c[i].Body, n.X, y + hh + 4, n.W, Math.Max(20, n.B - y - hh - 4), St(Math.Clamp(n.W / 14.5, 13, 17), fg2), line: 1.2, fit: AutoFitMode.Shrink));
            }
        }
        return s;
    }
    public Slide Stats(string title, string note, params (string V, string L)[] st)
    {
        var (s, r) = Page(title, "RAKAMLARLA"); bool left = K.Title == TitleMode.Left; int cols = left ? 2 : st.Length; double h = left ? r.H - 70 : Math.Min(r.H * .56, 190); var g = Grid(new(r.X, r.Y, r.W, h), st.Length, cols, 18);
        for (int i = 0; i < st.Length; i++) { CardBox(s, g[i], i, out var n, out _, out var f2); double vs = Math.Clamp(Math.Min(n.W / Math.Max(3, st[i].V.Length) * 1.55, n.H * .5), 24, 58); s.Elements.Add(Text(st[i].V, n.X, n.Y, n.W, n.H * .62, St(vs, "accent" + (i % 6 + 1), Th.TitleBold, "+h"), anchor: VAlign.Middle, fit: AutoFitMode.Shrink)); s.Elements.Add(Text(st[i].L, n.X, n.Y + n.H * .64, n.W, n.H * .36, St(14, f2), line: 1.05, fit: AutoFitMode.Shrink)); }
        s.Elements.Add(Text(note, r.X, r.Y + h + 22, Math.Min(r.W, 720), Math.Max(24, r.B - r.Y - h - 22), St(K.BodySize, "text2"), line: 1.2, fit: AutoFitMode.Shrink)); return s;
    }
    public Slide ChartText(string title, ChartElement c, string head, params string[] pts)
    {
        var (s, r) = Page(title, "VERİ"); bool left = K.Title == TitleMode.Left; double cw = left ? r.W : r.W * .6, ch = left ? r.H * .66 : r.H; c.Bounds = new(r.X, r.Y, cw, ch); c.FontSize = 12; s.Elements.Add(c); var t = left ? new Rect(r.X, r.Y + ch + 14, r.W, r.H - ch - 14) : new Rect(r.X + cw + 36, r.Y + 6, r.W - cw - 36, r.H - 6);
        if (!left) { s.Elements.Add(Text(head, t.X, t.Y, t.W, 62, St(21, "text", true, "+h"), line: 1.05, fit: AutoFitMode.Shrink)); s.Elements.Add(Box(t.X, t.Y + 72, 40, 3, K.Accent)); s.Elements.Add(Bullets(pts, t.X, t.Y + 90, t.W, t.H - 90, St(K.BodySize - 1), K.Accent, 10)); } else s.Elements.Add(Bullets(pts, t.X, t.Y, t.W, t.H, St(14), K.Accent, 4)); s.Elements[^1] = Fit((ShapeElement)s.Elements[^1]); return s;
    }
    static ShapeElement Fit(ShapeElement e) { e.Text.AutoFit = AutoFitMode.Shrink; return e; }
    public Slide TableSlide(string title, string[][] data, string? note = null)
    {
        var (s, r) = Page(title, "TABLO"); double h = Math.Min(r.H - (note != null ? 40 : 0), data.Length * 46); var t = ElementOps.CreateTable(data, new(r.X, r.Y, r.W, h), 14.5); t.StyleId = K.Table; t.Accent = K.Accent; double a = r.W * (data[0].Length > 3 ? .3 : .4); for (int i = 0; i < t.Cols; i++) t.ColWidths[i] = i == 0 ? a : (r.W - a) / (t.Cols - 1); s.Elements.Add(t); if (note != null) s.Elements.Add(Text(note, r.X, r.Y + h + 14, r.W, 24, St(12, "text2"))); return s;
    }
    public Slide Diagram(string title, string type, string? kicker, params DiagramItem[] it) { var (s, r) = Page(title, kicker); if (type is "process" or "flow") r = r with { Y = r.Y + 10, H = r.H - 20 }; s.Elements.Add(DiagramFactory.Create(type, it, r, Th)); return s; }
    public Slide Quote(string q, string who, ColorRef? bg = null, ColorRef? fg = null)
    {
        var s = Add("Alıntı", bg is { } b ? Fill.Solid(b) : K.Background?.Clone()); var f = fg ?? "text"; bool c = K.Title == TitleMode.Center; if (bg == null) K.Deco?.Invoke(this, s, ++_n); s.Elements.Add(Text("“", c ? 430 : 90, 30, 100, 170, St(120, K.Accent, true, "Playfair Display"), c ? HAlign.Center : HAlign.Left)); s.Elements.Add(Title(q, 100, 172, 760, 180, 32, f, c ? HAlign.Center : HAlign.Left, VAlign.Middle, 1.12)); s.Elements.Add(Text(who, 100, 374, 760, 30, St(16, f.WithAlpha(75)), c ? HAlign.Center : HAlign.Left)); return s;
    }
    public Slide ImageText(string title, string img, bool imageLeft, string lead, params string[] pts)
    {
        var s = Add(title, K.Background?.Clone()); K.Deco?.Invoke(this, s, ++_n); double iw = 400, x = imageLeft ? 0 : 560; if (Picture(img, x, 0, iw, 540) is { } i) s.Elements.Add(i); double tx = imageLeft ? 452 : K.Margin, tw = imageLeft ? 960 - 452 - K.Margin : 560 - K.Margin - 44;
        s.Elements.Add(Title(title, tx, K.Title == TitleMode.Band ? 104 : 66, tw, K.Title == TitleMode.Band ? 60 : 84, K.TitleSize, K.Title == TitleMode.Band ? "text" : K.TitleColor, v: VAlign.Bottom, line: 1.02)); s.Elements.Add(Text(lead, tx, 166, tw, 72, St(17, "text2"), line: 1.2, fit: AutoFitMode.Shrink)); s.Elements.Add(Fit(Bullets(pts, tx, 252, tw, 220, St(K.BodySize), K.Accent, 11))); return s;
    }
    public Slide Section(string no, string title, string sub, Fill bg, ColorRef fg)
    {
        var s = Add(title, bg); s.Elements.Add(Text(no, K.Margin, 60, 400, 180, St(120, fg.WithAlpha(28), true, "+h"), anchor: VAlign.Bottom)); s.Elements.Add(Title(title, K.Margin, 250, 760, 110, 48, fg)); s.Elements.Add(Sub(sub, K.Margin, 366, 640, 60, 19, fg.WithAlpha(78))); return s;
    }
    public Slide Team(string title, params (string Name, string Role)[] m)
    {
        var (s, r) = Page(title, "EKİP"); int cols = Math.Min(K.Title == TitleMode.Left ? 2 : 4, m.Length); var g = Grid(r, m.Length, cols, 22); for (int i = 0; i < m.Length; i++) { var c = g[i]; double d = Math.Min(c.W * .62, c.H * .56); ColorRef ac = "accent" + (i % 6 + 1); var ini = string.Concat(m[i].Name.Split(' ').Select(x => x[0])); s.Elements.Add(Oval(c.Center.X - d / 2, c.Y + 6, d, d, ac).With(ini, St(d / 3, On(ac), true, "+h"))); s.Elements.Add(Text(m[i].Name, c.X, c.Y + d + 18, c.W, 26, St(17, "text", true, "+h"), HAlign.Center, fit: AutoFitMode.Shrink)); s.Elements.Add(Text(m[i].Role, c.X, c.Y + d + 44, c.W, 24, St(13, "text2"), HAlign.Center, fit: AutoFitMode.Shrink)); } return s;
    }
    /// <summary>Kapaktaki öğelere sıralı giriş animasyonu ekler.</summary>
    public static Slide Animate(Slide s, AnimEffect e = AnimEffect.Fade, Dir d = Dir.Down)
    {
        bool first = true; foreach (var t in s.Elements.OfType<ShapeElement>().Where(x => x.Role is TextRole.Title or TextRole.Subtitle)) { s.Animations.Add(new() { TargetId = t.Id, Effect = e, Direction = d, DurationMs = 700, Trigger = AnimTrigger.AfterPrevious, DelayMs = first ? 200 : 100 }); first = false; } return s;
    }
}
