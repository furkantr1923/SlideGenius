using SkiaSharp;
using SlideGenius.Core.Animation;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

public sealed class RenderContext
{
    public required Presentation Doc { get; init; }
    public required ImageCache Images { get; init; }
    public FontService Fonts { get; init; } = FontService.Default;
    /// <summary>Editör: ipuçları, eksik medya işaretleri ve gizli nesne görünür.</summary>
    public bool Editor { get; init; }
    public int ImageMax { get; init; } = ImageCache.ScreenMax;
    /// <summary>Metni o anda yazılan nesne/hücre; ayrı çizildiği için atlanır.</summary>
    public string? SkipTextOf { get; init; }
    /// <summary>Sunumda oynayan videonun o anki karesi.</summary>
    public Func<string, SKImage?>? LiveFrame { get; init; }
    public bool HideMediaIcons { get; init; }
}

/// <summary>Slaytı SkiaSharp tuvaline çizer. Koordinat birimi punto.</summary>
public sealed class SlideRenderer(RenderContext ctx) : IShapeSites
{
    readonly Theme _th = ctx.Doc.Theme;
    SKColor C(ColorRef r) => new(r.Resolve(_th));

    public void DrawSlide(SKCanvas c, Slide s, IReadOnlyDictionary<string, AnimState>? anim = null, bool background = true)
    {
        if (background) DrawBackground(c, s);
        foreach (var e in s.Elements)
        {
            if (e.Hidden) continue; var a = AnimState.Default; if (anim != null && anim.TryGetValue(e.Id, out var st)) a = st;
            if (a.Visible && a.Opacity > 0) DrawElement(c, e, a);
        }
        DrawFooter(c, s);
    }
    public void DrawBackground(SKCanvas c, Slide s)
    {
        var r = SKRect.Create((float)ctx.Doc.Width, (float)ctx.Doc.Height); using var w = new SKPaint { Color = C("bg") }; c.DrawRect(r, w);
        using var p = new SKPath(); p.AddRect(r); DrawFill(c, p, ctx.Doc.BackgroundOf(s), new(0, 0, r.Width, r.Height));
    }
    void DrawFooter(SKCanvas c, Slide s)
    {
        var set = ctx.Doc.Settings; int i = ctx.Doc.Slides.IndexOf(s); if (i < 0) return; var (num, foot) = FooterElements(ctx.Doc, i); if (foot != null) DrawElement(c, foot, AnimState.Default); if (num != null) DrawElement(c, num, AnimState.Default);
    }
    /// <summary>Slayt numarası ve alt bilgi; PPTX aynı kutuları gerçek alan olarak yazar.</summary>
    public static (ShapeElement? Number, ShapeElement? Footer) FooterElements(Presentation d, int i)
    {
        var set = d.Settings; if (i == 0 && set.HideNumberOnFirst) return (null, null); double k = d.Height / 540; var bg = BgLum(d, d.Slides[i]); ColorRef col = bg is { } l ? l < .3 ? "#FFFFFF@75" : "#1B1F2A@65" : "text2"; var st = El.St(11 * k, col);
        return (set.ShowSlideNumbers ? El.Text((i + 1).ToString(), d.Width - 90 * k, d.Height - 30 * k, 66 * k, 18 * k, st, HAlign.Right, VAlign.Middle, TextRole.SlideNumber) : null, set.Footer.Length > 0 ? El.Text(set.Footer, 36 * k, d.Height - 30 * k, d.Width * .6, 18 * k, st, HAlign.Left, VAlign.Middle, TextRole.Footer) : null);
    }
    static double? BgLum(Presentation d, Slide s) { var f = d.BackgroundOf(s); return f.Kind switch { FillKind.Solid => ColorMath.Luminance(f.Color.Resolve(d.Theme) & 0xFFFFFF), FillKind.Gradient => ColorMath.Luminance((f.Stops?[^1].Color ?? f.Color).Resolve(d.Theme) & 0xFFFFFF), _ => null }; }

    public void DrawElement(SKCanvas c, SlideElement e, AnimState a)
    {
        c.Save(); var b = e.Bounds; float cx = (float)b.Center.X, cy = (float)b.Center.Y;
        if (!a.IsDefault)
        {
            if (a.Dx != 0 || a.Dy != 0) c.Translate((float)a.Dx, (float)a.Dy);
            if (a.Clip < 1) { var v = e.VisualBounds().Inflate(6); float f = (float)a.Clip; var cl = a.ClipDir switch { Dir.Left => new SKRect((float)v.X, (float)v.Y, (float)(v.X + v.W * f), (float)v.B), Dir.Right => new SKRect((float)(v.R - v.W * f), (float)v.Y, (float)v.R, (float)v.B), Dir.Up => new SKRect((float)v.X, (float)v.Y, (float)v.R, (float)(v.Y + v.H * f)), _ => new SKRect((float)v.X, (float)(v.B - v.H * f), (float)v.R, (float)v.B) }; c.ClipRect(cl); }
            if (a.Scale != 1) c.Scale((float)a.Scale, (float)a.Scale, cx, cy); if (a.Rotation != 0) c.RotateDegrees((float)a.Rotation, cx, cy);
        }
        double op = e.Opacity / 100 * a.Opacity; bool layer = op < .999; if (layer) { using var lp = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(Math.Clamp(op, 0, 1) * 255)) }; c.SaveLayer(lp); }
        if (e.Rotation != 0) c.RotateDegrees((float)e.Rotation, cx, cy);
        switch (e)
        {
            case ShapeElement s: DrawShape(c, s, a.TextFraction); break;
            case ConnectorElement l: DrawConnector(c, l); break;
            case ImageElement i: DrawImage(c, i); break;
            case IconElement i: DrawIcon(c, i); break;
            case FreeformElement f: DrawFreeform(c, f); break;
            case TableElement t: DrawTable(c, t); break;
            case ChartElement h: ChartRenderer.Draw(c, h, _th, ctx.Fonts); break;
            case MediaElement m: DrawMedia(c, m); break;
            case GroupElement g: foreach (var k in g.Children) if (!k.Hidden) DrawElement(c, k, AnimState.Default); break;
        }
        if (layer) c.Restore(); c.Restore();
    }

    // ---- dolgu, kenarlık, gölge ----
    void DrawFill(SKCanvas c, SKPath p, Fill f, Rect b, string mode = "norm")
    {
        if (f.Kind == FillKind.None || mode == "none") return;
        if (f.Kind == FillKind.Image)
        {
            var a = ctx.Doc.FindMedia(f.MediaId); if (a == null) return; c.Save(); c.ClipPath(p, SKClipOperation.Intersect, true); double cl = 0, ct = 0; if (ctx.Images.SizeOf(a) is { } z && z.Height > 0 && b.H > 0) { double i = z.Width / z.Height, x = b.W / b.H; if (i > x) cl = (1 - x / i) / 2; else ct = (1 - i / x) / 2; }
            using var ip = new SKPaint { Color = SKColors.White.WithAlpha((byte)(f.ImageAlpha * 2.55)) }; if (!ctx.Images.Draw(c, a, Sk(b), cl, ct, cl, ct, ip, ctx.ImageMax) && ctx.Editor) Missing(c, b, a.FileName); c.Restore(); return;
        }
        using var paint = FillPaint(f, b, mode); c.DrawPath(p, paint);
    }
    SKPaint FillPaint(Fill f, Rect b, string mode)
    {
        SKColor M(SKColor k) => mode switch { "darken" => Mix(k, 0, .4), "darkenLess" => Mix(k, 0, .2), "lighten" => Mix(k, 255, .4), "lightenLess" => Mix(k, 255, .2), _ => k }; var p = new SKPaint { IsAntialias = true };
        if (f.Kind == FillKind.Solid || f.Stops == null || f.Stops.Count < 2) { p.Color = M(C(f.Color)); return p; }
        var cols = f.Stops.OrderBy(s => s.Pos).Select(s => M(C(s.Color))).ToArray(); var pos = f.Stops.OrderBy(s => s.Pos).Select(s => (float)s.Pos).ToArray();
        if (f.Radial) p.Shader = SKShader.CreateRadialGradient(new((float)b.Center.X, (float)b.Center.Y), (float)Math.Max(1, Math.Sqrt(b.W * b.W + b.H * b.H) / 2), cols, pos, SKShaderTileMode.Clamp);
        else { double an = f.Angle * Math.PI / 180, dx = Math.Cos(an), dy = Math.Sin(an), len = Math.Abs(b.W * dx) + Math.Abs(b.H * dy); p.Shader = SKShader.CreateLinearGradient(new((float)(b.Center.X - dx * len / 2), (float)(b.Center.Y - dy * len / 2)), new((float)(b.Center.X + dx * len / 2), (float)(b.Center.Y + dy * len / 2)), cols, pos, SKShaderTileMode.Clamp); }
        return p;
        static SKColor Mix(SKColor k, int t, double a) { byte F(byte v) => (byte)(v + (t - v) * a); return new(F(k.Red), F(k.Green), F(k.Blue), k.Alpha); }
    }
    SKPaint StrokePaint(Stroke s, double scale = 1)
    {
        float w = (float)(s.Width * scale); var p = new SKPaint { Color = C(s.Color), IsStroke = true, StrokeWidth = w, IsAntialias = true, StrokeJoin = SKStrokeJoin.Miter, StrokeMiter = 8 };
        if (s.Dash != DashKind.Solid) { float q = Math.Max(w, .5f); p.PathEffect = SKPathEffect.CreateDash(s.Dash switch { DashKind.Dot => [q, q * 1.2f], DashKind.DashDot => [4 * q, 3 * q, q, 3 * q], DashKind.LongDash => [8 * q, 3 * q], _ => [4 * q, 3 * q] }, 0); } return p;
    }
    SKPaint? ShadowPaint(SlideElement e) { if (e.Shadow is not { } s) return null; var p = new SKPaint { Color = C(s.Color), IsAntialias = true }; if (s.Blur > .1) p.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(s.Blur / 2.4)); return p; }
    static (float, float) Off(Shadow s) { double a = s.Angle * Math.PI / 180; return ((float)(Math.Cos(a) * s.Distance), (float)(Math.Sin(a) * s.Distance)); }
    void WithShadow(SKCanvas c, SlideElement e, Action<SKPaint> draw)
    {
        using var p = ShadowPaint(e); if (p == null) return; var (dx, dy) = Off(e.Shadow!); double r = -e.Rotation * Math.PI / 180; c.Save(); c.Translate((float)(dx * Math.Cos(r) - dy * Math.Sin(r)), (float)(dx * Math.Sin(r) + dy * Math.Cos(r))); draw(p); c.Restore();
    }
    static SKRect Sk(Rect r) => new((float)r.X, (float)r.Y, (float)r.R, (float)r.B);

    public static ShapeGeometry GeometryOf(ShapeElement s)
    {
        if (s.CustomPath != null) { var g = new ShapeGeometry { TextRect = new(0, 0, s.W, s.H) }; var p = SKPath.ParseSvgPathData(s.CustomPath) ?? new SKPath(); if (s.PathW > 0 && s.PathH > 0) p.Transform(SKMatrix.CreateScale((float)(s.W / s.PathW), (float)(s.H / s.PathH))); g.Parts.Add((p, "norm", true)); foreach (var (x, y, a) in new[] { (.5, 0d, 270d), (0, .5, 180), (.5, 1, 90), (1, .5, 0) }) g.Sites.Add((new(s.W * x, s.H * y), a)); return g; }
        return PresetShapes.Build(s.Geometry, s.W, s.H, s.Adjust);
    }
    static Rect Place(Rect r, SlideElement e) => new(r.X + e.X, r.Y + e.Y, r.W, r.H);

    void DrawShape(SKCanvas c, ShapeElement s, double frac)
    {
        var g = GeometryOf(s); c.Save(); c.Translate((float)s.X, (float)s.Y); if (s.FlipH || s.FlipV) c.Scale(s.FlipH ? -1 : 1, s.FlipV ? -1 : 1, (float)s.W / 2, (float)s.H / 2);
        bool solid = s.Fill.Kind != FillKind.None; var lb = new Rect(0, 0, s.W, s.H);
        if (s.Shadow != null && (solid || s.Stroke != null)) WithShadow(c, s, p => { if (!solid) { p.IsStroke = true; p.StrokeWidth = (float)s.Stroke!.Width; } c.DrawPath(g.Outline, p); });
        foreach (var (path, mode, _) in g.Parts) DrawFill(c, path, s.Fill, lb, mode);
        if (s.Stroke is { Width: > 0 } st) { using var p = StrokePaint(st); foreach (var (path, _, k) in g.Parts) if (k) c.DrawPath(path, p); }
        c.Restore();
        if (ctx.SkipTextOf == s.Id) return;
        if (s.Text.IsEmpty)
        {
            if (!ctx.Editor || s.Prompt == null) return; var ph = s.Text.Clone(); ph.SetPlainText(s.Prompt); ph.ApplyStyle(x => x with { Color = "text2@60" }); DrawText(c, ph, s, 1); if (!solid && s.Stroke == null) { using var dp = new SKPaint { Color = C("text2@35"), IsStroke = true, StrokeWidth = 1, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([5, 4], 0) }; c.DrawRect(Sk(s.Bounds), dp); } return;
        }
        if (s.Shadow != null && !solid && s.Stroke == null) WithShadow(c, s, p => DrawText(c, s.Text, s, frac, p));
        DrawText(c, s.Text, s, frac);
    }
    /// <summary>Şeklin metin yerleşimi ve tuval dönüşümü (editör imleci de bunu kullanır).</summary>
    public (TextLayout Layout, Rect Box) LayoutOf(ShapeElement s, TextBody? body = null)
    {
        var tr = s.IsTextBox || s.Geometry == "rect" ? new Rect(0, 0, s.W, s.H) : GeometryOf(s).TextRect; if (s.FlipH) tr = tr with { X = s.W - tr.R }; if (s.FlipV) tr = tr with { Y = s.H - tr.B };
        var box = new Rect(s.X + tr.X, s.Y + tr.Y, tr.W, tr.H); return (TextLayout.Create(body ?? s.Text, box, _th, ctx.Fonts), box);
    }
    public static void ApplyTextTransform(SKCanvas c, TextBody b, Rect box)
    {
        if (b.VertRotation == 90) { c.Translate((float)box.R, (float)box.Y); c.RotateDegrees(90); } else if (b.VertRotation == 270) { c.Translate((float)box.X, (float)box.B); c.RotateDegrees(-90); } else c.Translate((float)box.X, (float)box.Y);
    }
    void DrawText(SKCanvas c, TextBody b, ShapeElement s, double frac, SKPaint? over = null) { var (l, box) = LayoutOf(s, b); c.Save(); ApplyTextTransform(c, b, box); l.Draw(c, over, frac); c.Restore(); }

    // ---- çizgi ----
    public static SKPath ConnectorPath(ConnectorElement l)
    {
        var r = l.Route(); var p = new SKPath(); p.MoveTo((float)r[0].X, (float)r[0].Y); if (r.Length == 2) { p.LineTo((float)r[1].X, (float)r[1].Y); return p; }
        if (l.Kind == ConnectorKind.Curved) { var m = new Pt((r[1].X + r[2].X) / 2, (r[1].Y + r[2].Y) / 2); Pt q1 = new((r[0].X + r[1].X) / 2, (r[0].Y + r[1].Y) / 2), q2 = new((r[2].X + r[3].X) / 2, (r[2].Y + r[3].Y) / 2); Pt k1 = new(r[1].X + (r[2].X - r[1].X) / 4, r[1].Y + (r[2].Y - r[1].Y) / 4), k2 = new(r[1].X + (r[2].X - r[1].X) * .75, r[1].Y + (r[2].Y - r[1].Y) * .75); p.CubicTo(F(q1), F(k1), F(m)); p.CubicTo(F(k2), F(q2), F(r[3])); }
        else foreach (var q in r.Skip(1)) p.LineTo(F(q)); return p; static SKPoint F(Pt a) => new((float)a.X, (float)a.Y);
    }
    void DrawConnector(SKCanvas c, ConnectorElement l)
    {
        using var path = ConnectorPath(l); using var p = StrokePaint(l.Stroke); if (l.Shadow != null) WithShadow(c, l, sp => { sp.IsStroke = true; sp.StrokeWidth = p.StrokeWidth; c.DrawPath(path, sp); });
        var r = l.Route().ToList(); for (int i = r.Count - 1; i > 0; i--) if (r[i].Dist(r[i - 1]) < .01 && r.Count > 2) r.RemoveAt(i); float w = Math.Max(1, p.StrokeWidth), hl = w * 3f; var trimmed = path;
        if (l.StartHead is ArrowHead.Triangle or ArrowHead.Stealth || l.EndHead is ArrowHead.Triangle or ArrowHead.Stealth) { using var pm = new SKPathMeasure(path); trimmed = new SKPath(); pm.GetSegment(l.StartHead is ArrowHead.Triangle or ArrowHead.Stealth ? hl * .7f : 0, pm.Length - (l.EndHead is ArrowHead.Triangle or ArrowHead.Stealth ? hl * .7f : 0), trimmed, true); }
        c.DrawPath(trimmed, p); if (trimmed != path) trimmed.Dispose(); if (r.Count >= 2) { Head(l.EndHead, r[^2], r[^1]); Head(l.StartHead, r[1], r[0]); }
        void Head(ArrowHead h, Pt from, Pt tip)
        {
            if (h == ArrowHead.None) return; double a = Math.Atan2(tip.Y - from.Y, tip.X - from.X); c.Save(); c.Translate((float)tip.X, (float)tip.Y); c.RotateRadians((float)a); using var f = new SKPaint { Color = p.Color, IsAntialias = true }; using var k = new SKPath(); float hw = w * 1.5f;
            switch (h)
            {
                case ArrowHead.Oval: c.DrawCircle(0, 0, hw, f); break; case ArrowHead.Diamond: k.AddPoly([new(-hw, 0), new(0, -hw), new(hw, 0), new(0, hw)]); c.DrawPath(k, f); break;
                case ArrowHead.Arrow: k.MoveTo(-hl, -hw); k.LineTo(0, 0); k.LineTo(-hl, hw); f.IsStroke = true; f.StrokeWidth = w; f.StrokeCap = SKStrokeCap.Round; c.DrawPath(k, f); break;
                default: k.AddPoly(h == ArrowHead.Stealth ? [new(-hl, -hw), new(0, 0), new(-hl, hw), new(-hl * .6f, 0)] : [new(-hl, -hw), new(0, 0), new(-hl, hw)]); c.DrawPath(k, f); break;
            }
            c.Restore();
        }
    }

    // ---- görsel, ikon, çizim ----
    void DrawImage(SKCanvas c, ImageElement i)
    {
        var a = ctx.Doc.FindMedia(i.MediaId); using var path = MaskPath(i.Mask, i.MaskAdjust, i.Bounds); if (i.Shadow != null) WithShadow(c, i, p => c.DrawPath(path, p)); c.Save(); if (i.FlipH || i.FlipV) c.Scale(i.FlipH ? -1 : 1, i.FlipV ? -1 : 1, (float)i.Center.X, (float)i.Center.Y);
        c.Save(); if (i.Mask != "rect") c.ClipPath(path, SKClipOperation.Intersect, true); SKPaint? ip = null; if (i.Grayscale || i.Brightness != 0) { float b = (float)(i.Brightness / 100); float[] m = i.Grayscale ? [.2126f, .7152f, .0722f, 0, b, .2126f, .7152f, .0722f, 0, b, .2126f, .7152f, .0722f, 0, b, 0, 0, 0, 1, 0] : [1, 0, 0, 0, b, 0, 1, 0, 0, b, 0, 0, 1, 0, b, 0, 0, 0, 1, 0]; ip = new SKPaint { ColorFilter = SKColorFilter.CreateColorMatrix(m) }; }
        if (a == null || !ctx.Images.Draw(c, a, Sk(i.Bounds), i.CropL, i.CropT, i.CropR, i.CropB, ip, ctx.ImageMax)) Missing(c, i.Bounds, a?.FileName ?? "Görsel"); ip?.Dispose(); c.Restore();
        if (i.Stroke is { Width: > 0 } s) { using var p = StrokePaint(s); c.DrawPath(path, p); } c.Restore();
    }
    public static SKPath MaskPath(string mask, Dictionary<string, double>? adj, Rect b) { var p = new SKPath(PresetShapes.Build(mask, b.W, b.H, adj).Outline); p.Transform(SKMatrix.CreateTranslation((float)b.X, (float)b.Y)); return p; }
    void Missing(SKCanvas c, Rect b, string name)
    {
        using var p = new SKPaint { Color = new SKColor(0x30E5484D) }; c.DrawRect(Sk(b), p); using var s = new SKPaint { Color = new SKColor(0xFFE5484D), IsStroke = true, StrokeWidth = 1.5f, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([6, 4], 0) }; c.DrawRect(Sk(b), s);
        var t = El.Text("Eksik medya\n" + name, b.X, b.Y, b.W, b.H, El.St(Math.Clamp(b.H / 9, 6, 13), "#E5484D", true), HAlign.Center, VAlign.Middle, fit: AutoFitMode.Shrink); DrawText(c, t.Text, t, 1);
    }
    public static SKPath IconPath(IconElement i) { var p = new SKPath(IconLibrary.GetPath(i.Icon)); var m = SKMatrix.CreateScale((float)(i.W / 24), (float)(i.H / 24)).PostConcat(SKMatrix.CreateTranslation((float)i.X, (float)i.Y)); p.Transform(m); return p; }
    void DrawIcon(SKCanvas c, IconElement i)
    {
        using var path = IconPath(i); using var p = new SKPaint { Color = C(i.Color), IsStroke = true, StrokeWidth = (float)(i.LineWidth * Math.Min(i.W, i.H) / 24), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true };
        c.Save(); if (i.FlipH || i.FlipV) c.Scale(i.FlipH ? -1 : 1, i.FlipV ? -1 : 1, (float)i.Center.X, (float)i.Center.Y); if (i.Shadow != null) WithShadow(c, i, s => { s.IsStroke = true; s.StrokeWidth = p.StrokeWidth; c.DrawPath(path, s); }); c.DrawPath(path, p); c.Restore();
    }
    public static SKPath FreeformPath(FreeformElement f)
    {
        var p = new SKPath(); var q = f.Points.Select(a => new SKPoint((float)(f.X + a.X * f.W), (float)(f.Y + a.Y * f.H))).ToList(); if (q.Count == 0) return p; p.MoveTo(q[0]); if (q.Count == 1) { p.LineTo(q[0].X + .1f, q[0].Y); return p; }
        if (!f.Smooth || q.Count < 3) foreach (var x in q.Skip(1)) p.LineTo(x); else { for (int i = 1; i < q.Count - 1; i++) p.QuadTo(q[i], new((q[i].X + q[i + 1].X) / 2, (q[i].Y + q[i + 1].Y) / 2)); p.LineTo(q[^1]); } if (f.Closed) p.Close(); return p;
    }
    void DrawFreeform(SKCanvas c, FreeformElement f)
    {
        using var path = FreeformPath(f); c.Save(); if (f.FlipH || f.FlipV) c.Scale(f.FlipH ? -1 : 1, f.FlipV ? -1 : 1, (float)f.Center.X, (float)f.Center.Y); if (f.Shadow != null) WithShadow(c, f, s => { if (!f.Closed) { s.IsStroke = true; s.StrokeWidth = (float)(f.Stroke?.Width ?? 1); } c.DrawPath(path, s); });
        if (f.Fill.Kind != FillKind.None) DrawFill(c, path, f.Fill, f.Bounds); if (f.Stroke is { Width: > 0 } s) { using var p = StrokePaint(s); p.StrokeCap = SKStrokeCap.Round; p.StrokeJoin = SKStrokeJoin.Round; c.DrawPath(path, p); } c.Restore();
    }
    void DrawMedia(SKCanvas c, MediaElement m)
    {
        var a = ctx.Doc.FindMedia(m.MediaId); var b = Sk(m.Bounds); bool missing = a == null || ctx.Images.IsMissing(a); if (!m.IsVideo && ctx.HideMediaIcons) return;
        if (m.IsVideo)
        {
            if (ctx.LiveFrame?.Invoke(m.Id) is { } fr) { using var q = new SKPaint { FilterQuality = SKFilterQuality.Medium }; c.DrawImage(fr, b, q); return; }
            using var bg = new SKPaint { Color = new SKColor(0xFF10131A) }; c.DrawRect(b, bg); if (ctx.Doc.FindMedia(m.PosterId) is { } po) ctx.Images.Draw(c, po, b, 0, 0, 0, 0, null, ctx.ImageMax); if (missing) { Missing(c, m.Bounds, a?.FileName ?? "Video"); return; } if (ctx.HideMediaIcons) return;
        }
        else if (missing) { Missing(c, m.Bounds, a?.FileName ?? "Ses"); return; }
        float r = m.IsVideo ? Math.Min(b.Width, b.Height) * .13f : Math.Min(b.Width, b.Height) / 2; r = Math.Max(6, r); using var p = new SKPaint { Color = m.IsVideo ? new SKColor(0xB0000000) : C("accent1"), IsAntialias = true }; c.DrawCircle(b.MidX, b.MidY, r, p);
        using var w = new SKPaint { Color = SKColors.White, IsAntialias = true }; using var k = new SKPath(); if (m.IsVideo) k.AddPoly([new(b.MidX - r * .32f, b.MidY - r * .48f), new(b.MidX + r * .52f, b.MidY), new(b.MidX - r * .32f, b.MidY + r * .48f)]); else { DrawIcon(c, new IconElement { Icon = "volume-2", X = b.MidX - r * .58, Y = b.MidY - r * .58, W = r * 1.16, H = r * 1.16, Color = "#FFFFFF" }); return; } c.DrawPath(k, w);
    }

    // ---- tablo ----
    void DrawTable(SKCanvas c, TableElement t)
    {
        if (t.Shadow != null) WithShadow(c, t, p => c.DrawRect(Sk(t.Bounds), p)); var looks = new List<(Rect R, CellLook L, TableCell C, int Row, int Col)>();
        for (int r = 0; r < t.Rows; r++) for (int k = 0; k < t.Cols; k++) if (!t.Cells[r][k].Merged) looks.Add((t.CellRect(r, k), TableStyles.Resolve(t, r, k, _th), t.Cells[r][k], r, k));
        foreach (var (r, l, _, _, _) in looks) { using var p = new SKPath(); p.AddRect(Sk(r)); DrawFill(c, p, l.Fill, r); }
        foreach (var (r, l, _, _, _) in looks) { B(l.Border.T, r.X, r.Y, r.R, r.Y); B(l.Border.B, r.X, r.B, r.R, r.B); B(l.Border.L, r.X, r.Y, r.X, r.B); B(l.Border.R, r.R, r.Y, r.R, r.B); }
        foreach (var (r, l, cell, row, col) in looks) { if (ctx.SkipTextOf == $"{t.Id}/{row}/{col}" || cell.Text.IsEmpty) continue; var ly = TextLayout.Create(TableStyles.StyledText(cell, l), r, _th, ctx.Fonts); c.Save(); ApplyTextTransform(c, cell.Text, r); ly.Draw(c); c.Restore(); }
        void B(Stroke? s, double x1, double y1, double x2, double y2) { if (s is not { Width: > 0 }) return; using var p = StrokePaint(s); c.DrawLine((float)x1, (float)y1, (float)x2, (float)y2, p); }
    }
    /// <summary>Satır yüksekliklerini metne göre büyütür (PowerPoint davranışı).</summary>
    public static bool FitTableRows(TableElement t, Theme th)
    {
        bool ch = false; for (int r = 0; r < t.Rows; r++) for (int k = 0; k < t.Cols; k++) { var cell = t.Cells[r][k]; if (cell.Merged || cell.RowSpan > 1 || cell.Text.VertRotation != 0) continue; double need = TextLayout.Create(TableStyles.StyledText(cell, TableStyles.Resolve(t, r, k, th)), t.CellRect(r, k), th).NeededHeight; if (need > t.RowHeights[r] + .3) { t.RowHeights[r] = need; ch = true; } }
        if (ch) t.SyncSize(); return ch;
    }

    // ---- bağlantı noktaları ve isabet ----
    public IReadOnlyList<(Pt P, double Angle)> SitesOf(SlideElement e)
    {
        List<(Pt P, double Angle)> l = e switch { ShapeElement s when !s.IsTextBox => GeometryOf(s).Sites, ImageElement i when i.Mask != "rect" => PresetShapes.Build(i.Mask, i.W, i.H, i.MaskAdjust).Sites, ConnectorElement => [], _ => [(new(e.W / 2, 0), 270), (new(0, e.H / 2), 180), (new(e.W / 2, e.H), 90), (new(e.W, e.H / 2), 0)] };
        if (l.Count == 0 && e is not ConnectorElement) l = [(new(e.W / 2, 0), 270), (new(0, e.H / 2), 180), (new(e.W / 2, e.H), 90), (new(e.W, e.H / 2), 0)];
        return l.Select(q => { double x = e.FlipH ? e.W - q.P.X : q.P.X, y = e.FlipV ? e.H - q.P.Y : q.P.Y; return (new Pt(e.X + x, e.Y + y).RotateAround(e.Center, e.Rotation), q.Angle + e.Rotation); }).ToList();
    }
    public bool Hit(SlideElement e, Pt p, double tol = 4)
    {
        var q = p.RotateAround(e.Center, -e.Rotation); var b = e.Bounds; if (!b.Inflate(tol + 6).Contains(q)) return false;
        switch (e)
        {
            case ConnectorElement l: { using var k = ConnectorPath(l); return Stroke(k, l.Stroke.Width); }
            case FreeformElement f: { using var k = FreeformPath(f); return f.Closed && f.Fill.Kind != FillKind.None && k.Contains((float)q.X, (float)q.Y) || Stroke(k, f.Stroke?.Width ?? 1); }
            case ShapeElement s when !s.IsTextBox: { if (!b.Inflate(tol).Contains(q)) return false; var g = GeometryOf(s); float x = (float)(s.FlipH ? s.W - (q.X - s.X) : q.X - s.X), y = (float)(s.FlipV ? s.H - (q.Y - s.Y) : q.Y - s.Y); if (s.Fill.Kind != FillKind.None || !s.Text.IsEmpty) { if (g.Outline.Contains(x, y)) return true; } if (!s.Text.IsEmpty && b.Contains(q)) return true; foreach (var (path, _, st) in g.Parts) if (st) { using var sp = new SKPaint { IsStroke = true, StrokeWidth = (float)((s.Stroke?.Width ?? 1) + tol * 2) }; using var o = sp.GetFillPath(path); if (o != null && o.Contains(x, y)) return true; } return false; }
            case GroupElement g: return g.Children.Any(k => !k.Hidden && Hit(k, q, tol)); default: return b.Contains(q);
        }
        bool Stroke(SKPath k, double w) { using var sp = new SKPaint { IsStroke = true, StrokeWidth = (float)(w + tol * 2) }; using var o = sp.GetFillPath(k); return o != null && o.Contains((float)q.X, (float)q.Y); }
    }
    public SKPicture Record(Slide s, IReadOnlyDictionary<string, AnimState>? anim = null) { using var r = new SKPictureRecorder(); var c = r.BeginRecording(SKRect.Create((float)ctx.Doc.Width, (float)ctx.Doc.Height)); DrawSlide(c, s, anim); return r.EndRecording(); }
    /// <summary>Slaytı bit eşleme çizer.</summary>
    public SKBitmap Render(Slide s, int width, IReadOnlyDictionary<string, AnimState>? anim = null, bool transparent = false)
    {
        double k = width / ctx.Doc.Width; var b = new SKBitmap(width, Math.Max(1, (int)Math.Round(ctx.Doc.Height * k)), SKColorType.Bgra8888, SKAlphaType.Premul); using var c = new SKCanvas(b); c.Clear(transparent ? SKColors.Transparent : SKColors.White); c.Scale((float)k); DrawSlide(c, s, anim, !transparent); return b;
    }
}
