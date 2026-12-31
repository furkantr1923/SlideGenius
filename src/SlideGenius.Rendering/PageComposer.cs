using SkiaSharp;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

public enum PaperKind { SlideSize, A4, A5, A3, Letter }
public sealed class PageOptions
{
    public PaperKind Paper { get; set; } = PaperKind.SlideSize;
    public bool Landscape { get; set; } = true;
    /// <summary>1, 2, 3, 4, 6 veya 9.</summary>
    public int SlidesPerPage { get; set; } = 1;
    public bool WithNotes { get; set; }
    public bool Frame { get; set; }
    public double Margin { get; set; } = 28;
    public bool Grayscale { get; set; }
    public bool PageNumbers { get; set; }
}

/// <summary>Slaytları kâğıda yerleştirir; PDF, yazdırma önizlemesi ve yazıcı aynı sayfayı çizer.</summary>
public sealed class PageComposer(RenderContext ctx, IReadOnlyList<Slide> slides, PageOptions o)
{
    readonly SlideRenderer _r = new(ctx);
    public int PageCount => slides.Count == 0 ? 0 : o.WithNotes ? slides.Count : (slides.Count + Per - 1) / Per;
    int Per => Math.Max(1, o.SlidesPerPage);
    public static (double W, double H) PaperSize(PaperKind k) => k switch { PaperKind.A5 => (419.53, 595.28), PaperKind.A3 => (841.89, 1190.55), PaperKind.Letter => (612, 792), _ => (595.28, 841.89) };
    public (double W, double H) PageSize
    {
        get
        {
            if (o.Paper == PaperKind.SlideSize && !o.WithNotes && Per == 1) return (ctx.Doc.Width, ctx.Doc.Height);
            var (w, h) = PaperSize(o.Paper); return o.Landscape ? (h, w) : (w, h);
        }
    }
    public void DrawPage(SKCanvas c, int page)
    {
        var (W, H) = PageSize; SKPaint? gray = null; if (o.Grayscale) { gray = new SKPaint { ColorFilter = SKColorFilter.CreateColorMatrix([.2126f, .7152f, .0722f, 0, 0, .2126f, .7152f, .0722f, 0, 0, .2126f, .7152f, .0722f, 0, 0, 0, 0, 0, 1, 0]) }; c.SaveLayer(gray); }
        using (var white = new SKPaint { Color = SKColors.White }) c.DrawRect(0, 0, (float)W, (float)H, white);
        if (o.Paper == PaperKind.SlideSize && !o.WithNotes && Per == 1) Put(c, slides[page], new(0, 0, W, H));
        else if (o.WithNotes)
        {
            double m = o.Margin, top = o.Landscape ? H - 2 * m : (H - 3 * m) * .45; var s = slides[page]; var a = o.Landscape ? Fit(new(m, m, (W - 3 * m) * .55, H - 2 * m)) : Fit(new(m, m, W - 2 * m, top)); Put(c, s, a);
            var n = o.Landscape ? new Rect(a.R + m, a.Y, W - a.R - 2 * m, H - a.Y - m - 14) : new Rect(m, a.B + m, W - 2 * m, H - a.B - 2 * m - 14); if (s.Notes.Length > 0) Notes(c, s.Notes, n);
        }
        else
        {
            int per = Per; var (cols, rows) = per switch { 1 => (1, 1), 2 => o.Landscape ? (2, 1) : (1, 2), 3 => (2, 3), 4 => (2, 2), 6 => o.Landscape ? (3, 2) : (2, 3), _ => (3, 3) }; double m = o.Margin, g = per == 1 ? 0 : 16, cw = (W - 2 * m - g * (cols - 1)) / cols, ch = (H - 2 * m - g * (rows - 1)) / rows;
            for (int i = 0; i < per && page * per + i < slides.Count; i++)
            {
                if (per == 3) { var cell = new Rect(m, m + i * (ch + g), cw, ch); var a = Fit(cell); Put(c, slides[page * 3 + i], a); using var lp = new SKPaint { Color = new SKColor(0xFFC4C9D4), StrokeWidth = .6f, IsAntialias = true }; for (double y = a.Y + 18; y < a.B; y += 20) c.DrawLine((float)(m + cw + g), (float)y, (float)(W - m), (float)y, lp); }
                else Put(c, slides[page * per + i], Fit(new(m + i % cols * (cw + g), m + i / cols * (ch + g), cw, ch)));
            }
        }
        if (o.PageNumbers && PageCount > 0) { var t = El.Text($"{page + 1} / {PageCount}", 0, H - 20, W, 14, El.St(9, "#7A8294"), HAlign.Center); _r.DrawElement(c, t, SlideGenius.Core.Animation.AnimState.Default); }
        if (gray != null) { c.Restore(); gray.Dispose(); }
    }
    Rect Fit(Rect r) { double k = Math.Min(r.W / ctx.Doc.Width, r.H / ctx.Doc.Height), w = ctx.Doc.Width * k, h = ctx.Doc.Height * k; return new(r.X + (r.W - w) / 2, r.Y + (o.WithNotes || Per > 1 ? 0 : (r.H - h) / 2), w, h); }
    void Put(SKCanvas c, Slide s, Rect r)
    {
        c.Save(); c.ClipRect(new((float)r.X, (float)r.Y, (float)r.R, (float)r.B)); c.Translate((float)r.X, (float)r.Y); c.Scale((float)(r.W / ctx.Doc.Width)); _r.DrawSlide(c, s); c.Restore();
        if (o.Frame || o.WithNotes || Per > 1) { using var p = new SKPaint { Color = new SKColor(0xFFB9BFCC), IsStroke = true, StrokeWidth = .7f, IsAntialias = true }; c.DrawRect((float)r.X, (float)r.Y, (float)r.W, (float)r.H, p); }
    }
    void Notes(SKCanvas c, string text, Rect r) => _r.DrawElement(c, El.Text(text, r.X, r.Y, r.W, r.H, El.St(12, "#1B1F2A") with { Font = "Inter" }, line: 1.15, after: 4, fit: AutoFitMode.Shrink), SlideGenius.Core.Animation.AnimState.Default);
}
