using System.Globalization;
using SkiaSharp;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

/// <summary>Grafikleri PowerPoint'in yerleşimine yakın biçimde çizer.</summary>
public static class ChartRenderer
{
    static readonly CultureInfo Tr = new("tr-TR");
    public static string Fmt(double v, string f)
    {
        if (f is "General" or "") return v.ToString(Math.Abs(v) >= 1000 ? "#,##0.##" : "0.##", Tr);
        if (f.EndsWith('%')) return "%" + (v * 100).ToString(f.TrimEnd('%'), Tr);
        return v.ToString(f.Replace("\"", "'"), Tr);
    }
    public static (double Min, double Max, double Step) Axis(double lo, double hi, bool zero = true)
    {
        if (zero) { lo = Math.Min(0, lo); hi = Math.Max(0, hi); } if (hi - lo < 1e-9) hi = lo + 1;
        double raw = (hi - lo) / 5, mag = Math.Pow(10, Math.Floor(Math.Log10(raw))), n = raw / mag, step = (n < 1.5 ? 1 : n < 3 ? 2 : n < 7 ? 5 : 10) * mag;
        double a = Math.Floor(lo / step + 1e-9) * step, b = Math.Ceiling(hi / step - 1e-9) * step; if (hi > 0 && b - hi < (hi - lo) * .05) b += step; return (a, b, step);
    }

    public static void Draw(SKCanvas c, ChartElement ch, Theme th, FontService fs, double grow = 1)
    {
        ChartElement? raw = null;
        if (ch.Percent && ch.Stacked && ch.Kind is ChartKind.Column or ChartKind.Bar or ChartKind.Area && ch.Percent)
        {   // yüzdeye çevrilmiş kopya; etiketler özgün değeri gösterir
            var o = ch; ch = Json.Clone(ch); ch.Percent = false; ch.NumberFormat = "0%"; ch.YMin ??= 0; ch.YMax ??= 1; int nn = ch.Series.Max(s => s.Values.Count);
            for (int i = 0; i < nn; i++) { double t = ch.Series.Sum(s => Math.Abs(s.Values.ElementAtOrDefault(i) ?? 0)); if (t > 0) foreach (var s in ch.Series) if (i < s.Values.Count) s.Values[i] /= t; } raw = o;
        }
        double fz = ch.FontSize; var col = new SKColor(ch.TextColor.Resolve(th)); using var tp = new SKPaint { Color = col, IsAntialias = true };
        using var f = FontService.MakeFont(fs.Get(th.BodyFont, false, false), (float)fz); using var fb = FontService.MakeFont(fs.Get(th.HeadingFont, true, false), (float)(fz * 1.35)); using var ft = FontService.MakeFont(fs.Get(th.BodyFont, true, false), (float)fz);
        SKColor C(ColorRef r) => new(r.Resolve(th));
        void T(string s, double x, double y, SKFont q, int al = 0, SKPaint? p = null) { if (s.Length == 0) return; float w = Mw(q, s); c.DrawText(s, (float)(x - (al == 0 ? 0 : al == 1 ? w / 2 : w)), (float)y, q, p ?? tp); }
        var r = new Rect(ch.X, ch.Y, ch.W, ch.H); double pad = 4, top = r.Y + pad, bot = r.B - pad, L = r.X + pad, R = r.R - pad;
        if (!string.IsNullOrWhiteSpace(ch.Title)) { using var p = new SKPaint { Color = new SKColor(((ColorRef)"text").Resolve(th)), IsAntialias = true }; T(ch.Title, r.Center.X, top + fz * 1.35, fb, 1, p); top += fz * 2.2; }
        bool pie = ch.Kind is ChartKind.Pie or ChartKind.Doughnut; var pts = pie || (ch.VaryColors && ch.Series.Count == 1 && ch.Kind is ChartKind.Column or ChartKind.Bar);
        // gösterge
        if (ch.Legend != LegendPos.None && ch.Series.Count > 0)
        {
            var items = pts ? ch.Categories.Select((n, i) => (n, C(ch.PointColor(i, th)))).ToList() : ch.Series.Select((s, i) => (s.Name, C(ch.SeriesColor(i, th)))).ToList(); double sw = fz * .8;
            if (ch.Legend == LegendPos.Right)
            {
                double w = Math.Min(ch.W * .38, items.Max(i => Mw(f, i.Item1)) + sw + 14), rowH = fz * 1.6, y = (top + bot) / 2 - items.Count * rowH / 2; R -= w + 6;
                foreach (var (n, k) in items) { using var p = new SKPaint { Color = k, IsAntialias = true }; c.DrawRoundRect((float)(R + 10), (float)(y + rowH / 2 - sw / 2), (float)sw, (float)sw, 2, 2, p); T(Clip(n, f, w - sw - 10), R + 10 + sw + 5, y + rowH / 2 + fz * .36, f); y += rowH; }
            }
            else
            {
                double avail = R - L; var rows = new List<List<(string, SKColor, double)>> { new() }; double x = 0;
                foreach (var (n, k) in items) { double w = Mw(f, n) + sw + 20; if (x + w > avail && rows[^1].Count > 0) { rows.Add([]); x = 0; } rows[^1].Add((n, k, w)); x += w; }
                double rh = fz * 1.6, H = rows.Count * rh, y = ch.Legend == LegendPos.Top ? top : bot - H; if (ch.Legend == LegendPos.Top) top += H + 4; else bot -= H + 5;
                foreach (var row in rows) { x = r.Center.X - (row.Sum(q => q.Item3) - 14) / 2; foreach (var (n, k, w) in row) { using var p = new SKPaint { Color = k, IsAntialias = true }; c.DrawRoundRect((float)x, (float)(y + rh / 2 - sw / 2), (float)sw, (float)sw, 2, 2, p); T(n, x + sw + 5, y + rh / 2 + fz * .36, f); x += w; } y += rh; }
            }
        }
        if (ch.Series.Count == 0 || ch.Series.All(s => s.Values.Count == 0)) { T("Veri yok", r.Center.X, r.Center.Y, f, 1); return; }
        if (pie) { DrawPie(); return; }

        // eksenler
        bool bar = ch.Kind == ChartKind.Bar, sc = ch.Kind == ChartKind.Scatter; int nCat = sc ? 0 : Math.Max(ch.Categories.Count, ch.Series.Max(s => s.Values.Count)); bool stack = ch.Stacked && ch.Kind is ChartKind.Column or ChartKind.Bar or ChartKind.Area && ch.Stacked;
        var vals = ch.Series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty(0).ToList(); double lo = vals.Min(), hi = vals.Max();
        if (stack) { lo = 0; hi = 0; for (int i = 0; i < nCat; i++) { double a = 0, b = 0; foreach (var s in ch.Series) { var v = V(s, i) ?? 0; if (v > 0) a += v; else b += v; } hi = Math.Max(hi, a); lo = Math.Min(lo, b); } }
        var (mn, mx, st) = Axis(lo, hi, !(ch.Kind is ChartKind.Line or ChartKind.Scatter) || lo <= 0 || lo / hi < .8); if (ch.YMin is { } a0) mn = a0; if (ch.YMax is { } a1) mx = a1; if (mx <= mn) mx = mn + 1; if ((mx - mn) / st > 12 || (mx - mn) / st < 2) st = Axis(0, mx - mn).Step;
        var ticks = new List<double>(); for (double v = mn; v <= mx + st * 1e-6; v += st) ticks.Add(Math.Abs(v) < st * 1e-9 ? 0 : v);
        double xmn = 0, xmx = 1, xst = 1; if (sc) { var xs = ch.Series.SelectMany(s => s.XValues ?? []).DefaultIfEmpty(0).ToList(); (xmn, xmx, xst) = Axis(xs.Min(), xs.Max(), xs.Min() <= 0 || xs.Min() / xs.Max() < .5); }
        double lab = ch.ShowAxes ? fz * 1.5 : 2; if (!string.IsNullOrWhiteSpace(ch.XTitle)) { T(ch.XTitle, (L + R) / 2 + 10, bot - fz * .3, ft, 1); bot -= fz * 1.6; }
        if (!string.IsNullOrWhiteSpace(ch.YTitle)) { c.Save(); c.Translate((float)(L + fz * .9), (float)((top + bot) / 2)); c.RotateDegrees(-90); T(ch.YTitle, 0, 0, ft, 1); c.Restore(); L += fz * 1.6; }
        double axisW = 0; if (ch.ShowAxes) axisW = bar ? Math.Min(ch.W * .35, ch.Categories.Select(s => (double)Mw(f, s)).DefaultIfEmpty(0).Max()) + 8 : ticks.Max(t => (double)Mw(f, Fmt(t, ch.NumberFormat))) + 8;
        var P = new Rect(L + axisW, top + fz * .5, Math.Max(1, R - L - axisW - (bar || sc ? fz : 2)), Math.Max(1, bot - top - lab - fz * .5));
        double Yv(double v) => P.B - (v - mn) / (mx - mn) * P.H; double Xv(double v) => P.X + (v - mn) / (mx - mn) * P.W;
        using var grid = new SKPaint { Color = col.WithAlpha((byte)(col.Alpha * .22)), StrokeWidth = .75f, IsStroke = true, IsAntialias = true }; using var axp = new SKPaint { Color = col.WithAlpha((byte)(col.Alpha * .55)), StrokeWidth = 1, IsStroke = true, IsAntialias = true };
        foreach (var t in ticks)
        {
            if (bar) { float x = (float)Xv(t); if (ch.ShowGrid) c.DrawLine(x, (float)P.Y, x, (float)P.B, grid); if (ch.ShowAxes) T(Fmt(t, ch.NumberFormat), x, P.B + fz * 1.2, f, 1); }
            else { float y = (float)Yv(t); if (ch.ShowGrid) c.DrawLine((float)P.X, y, (float)P.R, y, grid); if (ch.ShowAxes) T(Fmt(t, ch.NumberFormat), P.X - 6, y + fz * .35, f, 2); }
        }
        double b0 = Math.Clamp(0, mn, mx); if (ch.ShowAxes) { if (bar) c.DrawLine((float)Xv(b0), (float)P.Y, (float)Xv(b0), (float)P.B, axp); else c.DrawLine((float)P.X, (float)Yv(b0), (float)P.R, (float)Yv(b0), axp); }
        double cw = nCat > 0 ? (bar ? P.H : P.W) / nCat : 0; int m = ch.Series.Count;
        if (sc) { for (double v = xmn; v <= xmx + xst * 1e-6; v += xst) if (ch.ShowAxes) T(Fmt(v, "General"), P.X + (v - xmn) / (xmx - xmn) * P.W, P.B + fz * 1.2, f, 1); }
        else if (ch.ShowAxes)
        {
            bool edge = ch.Kind == ChartKind.Area; double sp = edge && nCat > 1 ? P.W / (nCat - 1) : cw; double maxL = ch.Categories.Select(s => (double)Mw(f, s)).DefaultIfEmpty(0).Max(); int skip = bar ? Math.Max(1, (int)Math.Ceiling(fz * 1.15 / cw)) : 1; if (!bar && nCat > 14) skip = Math.Max(1, (int)Math.Ceiling(Math.Min(maxL, 60) / sp));
            for (int i = 0; i < ch.Categories.Count; i += skip)
                if (bar) T(Clip(ch.Categories[i], f, axisW - 8), P.X - 6, P.Y + cw * (i + .5) + fz * .35, f, 2); else T(Clip(ch.Categories[i], f, sp * skip - 2), P.X + (edge ? sp * i : cw * (i + .5)), P.B + fz * 1.2, f, 1);
        }
        void Label(double v, double x, double y, int al, SKColor? k = null) { using var p = new SKPaint { Color = k ?? new SKColor(((ColorRef)"text").Resolve(th)), IsAntialias = true }; T(Fmt(v, raw?.NumberFormat ?? ch.NumberFormat), x, y, ft, al, p); }

        switch (ch.Kind)
        {
            case ChartKind.Column or ChartKind.Bar:
                double gap = ch.GapWidth / 100.0, bw = stack ? cw / (1 + gap) : cw / (m + gap), off = (cw - (stack ? bw : bw * m)) / 2;
                for (int i = 0; i < nCat; i++)
                {
                    double up = 0, dn = 0;
                    for (int s = 0; s < m; s++)
                    {
                        if (V(ch.Series[s], i) is not { } v) continue; double v0 = b0, v1 = v; if (stack) { if (v >= 0) { v0 = up; v1 = up += v; } else { v0 = dn; v1 = dn += v; } } v0 = Math.Clamp(v0, mn, mx); v1 = Math.Clamp(v1, mn, mx); v1 = v0 + (v1 - v0) * grow;
                        using var p = new SKPaint { Color = pts ? C(ch.PointColor(i, th)) : C(ch.SeriesColor(s, th)), IsAntialias = true }; double q = off + (stack ? 0 : bw * s), g = stack || m == 1 ? 0 : bw * .05;
                        if (bar) { double y = P.Y + cw * i + q; c.DrawRect(SKRect.Create((float)Math.Min(Xv(v0), Xv(v1)), (float)(y + g), (float)Math.Abs(Xv(v1) - Xv(v0)), (float)(bw - 2 * g)), p); if (ch.ShowLabels) { if (stack) Label(raw?.Series[s].Values[i] ?? v, (Xv(v0) + Xv(v1)) / 2, y + bw / 2 + fz * .35, 1, On(p.Color)); else Label(v, Xv(v1) + (v < 0 ? -4 : 4), y + bw / 2 + fz * .35, v < 0 ? 2 : 0); } }
                        else { double x = P.X + cw * i + q; c.DrawRect(SKRect.Create((float)(x + g), (float)Math.Min(Yv(v0), Yv(v1)), (float)(bw - 2 * g), (float)Math.Abs(Yv(v1) - Yv(v0))), p); if (ch.ShowLabels) { if (stack) Label(raw?.Series[s].Values[i] ?? v, x + bw / 2, (Yv(v0) + Yv(v1)) / 2 + fz * .35, 1, On(p.Color)); else Label(v, x + bw / 2, Yv(v1) + (v < 0 ? fz * 1.1 : -4), 1); } }
                    }
                }
                break;
            case ChartKind.Line:
                for (int s = 0; s < m; s++)
                {
                    var seg = new List<SKPoint>(); using var p = new SKPaint { Color = C(ch.SeriesColor(s, th)), IsStroke = true, StrokeWidth = 2.25f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true }; using var d = new SKPaint { Color = p.Color, IsAntialias = true };
                    for (int i = 0; i <= nCat; i++) { var v = i < nCat ? V(ch.Series[s], i) : null; if (v is { } q) seg.Add(new((float)(P.X + cw * (i + .5)), (float)Yv(b0 + (q - b0) * grow))); else { if (seg.Count > 1) { using var pa = Poly(seg, ch.Smooth); c.DrawPath(pa, p); } foreach (var z in seg) c.DrawCircle(z, 3.2f, d); seg.Clear(); } }
                    if (ch.ShowLabels) for (int i = 0; i < nCat; i++) if (V(ch.Series[s], i) is { } q) Label(q, P.X + cw * (i + .5), Yv(q) - 7, 1);
                }
                break;
            case ChartKind.Area:
                var labels = new List<(double, double, double, SKColor)>(); var acc = new double[nCat]; double sx = nCat > 1 ? P.W / (nCat - 1) : P.W;
                for (int s = 0; s < m; s++)
                {
                    var upr = new List<SKPoint>(); var lwr = new List<SKPoint>(); for (int i = 0; i < nCat; i++) { double v = (V(ch.Series[s], i) ?? 0) * grow, v0 = stack ? acc[i] : b0; if (stack) v = acc[i] += v; upr.Add(new((float)(P.X + sx * i), (float)Yv(v))); lwr.Add(new((float)(P.X + sx * i), (float)Yv(v0))); }
                    using var pa = Poly(upr, false); for (int i = lwr.Count - 1; i >= 0; i--) pa.LineTo(lwr[i]); pa.Close(); var k = C(ch.SeriesColor(s, th)); using var p = new SKPaint { Color = stack ? k : k.WithAlpha((byte)(k.Alpha * .78)), IsAntialias = true }; c.DrawPath(pa, p);
                    if (ch.ShowLabels) for (int i = 0; i < nCat; i++) if (V(ch.Series[s], i) is { } q) labels.Add((raw?.Series[s].Values[i] ?? q, Math.Clamp(upr[i].X, P.X + 10, P.R - 10), (upr[i].Y + lwr[i].Y) / 2 + fz * .35, On(k)));
                }
                foreach (var (q, x, y, k) in labels) Label(q, x, y, 1, k);
                break;
            case ChartKind.Scatter:
                for (int s = 0; s < m; s++)
                {
                    using var d = new SKPaint { Color = C(ch.SeriesColor(s, th)), IsAntialias = true }; var xs = ch.Series[s].XValues ?? Enumerable.Range(1, ch.Series[s].Values.Count).Select(i => (double)i).ToList();
                    for (int i = 0; i < Math.Min(xs.Count, ch.Series[s].Values.Count); i++) if (ch.Series[s].Values[i] is { } v) { double x = P.X + (xs[i] - xmn) / (xmx - xmn) * P.W, y = Yv(v); c.DrawCircle((float)x, (float)y, 4.5f, d); if (ch.ShowLabels) Label(v, x, y - 8, 1); }
                }
                break;
        }

        void DrawPie()
        {
            var s = ch.Series[0]; var v = s.Values.Select(q => Math.Max(0, q ?? 0)).ToList(); double sum = v.Sum(); if (sum <= 0) { T("Veri yok", r.Center.X, r.Center.Y, f, 1); return; }
            double cx = (L + R) / 2, cy = (top + bot) / 2, rad = Math.Max(4, Math.Min(R - L, bot - top) / 2 - 3); double a = -90; var oval = SKRect.Create((float)(cx - rad), (float)(cy - rad), (float)(2 * rad), (float)(2 * rad)); bool d = ch.Kind == ChartKind.Doughnut; double ir = rad * .58; var inn = SKRect.Create((float)(cx - ir), (float)(cy - ir), (float)(2 * ir), (float)(2 * ir));
            using var sep = new SKPaint { Color = new SKColor(((ColorRef)"bg").Resolve(th)), IsStroke = true, StrokeWidth = 1.5f, IsAntialias = true };
            for (int i = 0; i < v.Count; i++)
            {
                double sw = v[i] / sum * 360 * grow; if (sw <= 0) continue; using var p = new SKPaint { Color = C(ch.PointColor(i, th)), IsAntialias = true }; using var pa = new SKPath(); float S = (float)Math.Min(sw, 359.99);
                if (d) { pa.ArcTo(oval, (float)a, S, true); pa.ArcTo(inn, (float)a + S, -S, false); pa.Close(); } else { if (S < 359.9f) pa.MoveTo((float)cx, (float)cy); pa.ArcTo(oval, (float)a, S, S >= 359.9f); pa.Close(); }
                c.DrawPath(pa, p); if (v.Count(q => q > 0) > 1) c.DrawPath(pa, sep);
                if (ch.ShowLabels && sw > 12) { double an = (a + sw / 2) * Math.PI / 180, lr = d ? (rad + ir) / 2 : rad * .68; using var q = new SKPaint { Color = On(p.Color), IsAntialias = true }; T("%" + (v[i] / sum * 100).ToString("0.#", Tr), cx + Math.Cos(an) * lr, cy + Math.Sin(an) * lr + fz * .35, ft, 1, q); }
                a += sw;
            }
        }
        static double? V(ChartSeries s, int i) => i < s.Values.Count ? s.Values[i] : null;
    }
    static SKColor On(SKColor k) => ColorMath.Contrast((uint)k & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? SKColors.White : new SKColor(0xFF12151C);
    static float Mw(SKFont f, string s) => f.MeasureText(f.Typeface.GetGlyphs(s));
    static string Clip(string s, SKFont f, double w) { if (Mw(f, s) <= w) return s; while (s.Length > 1 && Mw(f, s + "…") > w) s = s[..^1]; return s + "…"; }
    static SKPath Poly(List<SKPoint> p, bool smooth)
    {
        var k = new SKPath(); if (p.Count == 0) return k; k.MoveTo(p[0]); if (!smooth || p.Count < 3) { foreach (var q in p.Skip(1)) k.LineTo(q); return k; }
        for (int i = 0; i < p.Count - 1; i++) { var a = p[Math.Max(0, i - 1)]; var b = p[i]; var c = p[i + 1]; var d = p[Math.Min(p.Count - 1, i + 2)]; k.CubicTo(b.X + (c.X - a.X) / 6, b.Y + (c.Y - a.Y) / 6, c.X - (d.X - b.X) / 6, c.Y - (d.Y - b.Y) / 6, c.X, c.Y); }
        return k;
    }
}
