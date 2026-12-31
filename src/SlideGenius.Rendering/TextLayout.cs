using SkiaSharp;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

/// <summary>
/// Zengin metin yerleşimi: satır kırma, hizalama, madde işareti, otomatik küçültme, imleç ve seçim hesabı.
/// Ekran, PNG ve PDF aynı yerleşimi kullanır.
/// </summary>
public sealed class TextLayout
{
    public sealed class Frag { public double X, W; public int Start, Length; public string Text = ""; public TextStyle Style = null!; public SKFont Font = null!; public float[] Adv = []; public double BaselineShift; }
    public sealed class Line
    {
        public int Para, Start, End; public double X, Top, Height, Baseline, Width, Ascent; public List<Frag> Frags = []; public string? Bullet; public double BulletX; public TextStyle? BulletStyle; public bool Last;
        /// <summary>Başlangıçtan itibaren her karakterin sol kenarı (satır içi, X dahil).</summary>
        public double[] CharX = [0];
    }
    public List<Line> Lines { get; } = [];
    public double Width { get; private set; }
    public double ContentHeight { get; private set; }
    public double ContentWidth { get; private set; }
    /// <summary>Otomatik sığdırmada uygulanan ölçek (0.25-1).</summary>
    public double Scale { get; private set; } = 1;
    public bool Overflows { get; private set; }
    /// <summary>Bir sözcük satıra sığmayıp ortadan bölündü.</summary>
    public bool BrokenWord { get; private set; }
    /// <summary>Metnin çizildiği alan (kutu koordinatı).</summary>
    public Rect Area { get; private set; }
    readonly TextBody _b; readonly Theme _th; readonly FontService _fs;
    TextLayout(TextBody b, Theme t, FontService f) { _b = b; _th = t; _fs = f; }

    /// <param name="box">Metnin kutusu (şeklin metin alanı).</param>
    public static TextLayout Create(TextBody body, Rect box, Theme theme, FontService? fonts = null)
    {
        fonts ??= FontService.Default;
        var l = new TextLayout(body, theme, fonts); bool vert = body.VertRotation is 90 or 270;
        double iw = body.InsetL + body.InsetR, ih = body.InsetT + body.InsetB;
        double w = Math.Max(1, (vert ? box.H : box.W) - iw), h = Math.Max(1, (vert ? box.W : box.H) - ih);
        l.Do(w, 1);
        bool Bad() => l.ContentHeight > h + .5 || l.ContentWidth > w * 1.045 || l.BrokenWord;
        if (body.AutoFit == AutoFitMode.Shrink && Bad())
        {
            double lo = .2, hi = 1;
            for (int i = 0; i < 9; i++) { double m = (lo + hi) / 2; l.Do(w, m); if (Bad()) hi = m; else lo = m; }
            l.Do(w, Math.Floor(lo * 200) / 200);
        }
        l.Overflows = !body.IsEmpty && (l.ContentHeight > h + 1.5 || l.ContentWidth > w * 1.05);
        double y0 = body.InsetT + body.Anchor switch { VAlign.Middle => (h - l.ContentHeight) / 2, VAlign.Bottom => h - l.ContentHeight, _ => 0 };
        foreach (var x in l.Lines) { x.Top += y0; x.Baseline += y0; x.X += body.InsetL; x.BulletX += body.InsetL; for (int i = 0; i < x.CharX.Length; i++) x.CharX[i] += body.InsetL; foreach (var f in x.Frags) f.X += body.InsetL; }
        l.Area = new(body.InsetL, body.InsetT, w, h);
        return l;
    }

    /// <summary>Kutu yüksekliği otomatik büyürken gereken yükseklik.</summary>
    public double NeededHeight => ContentHeight + _b.InsetT + _b.InsetB;

    (SKFont F, SKFontMetrics M, double Size) Font(TextStyle s, double k)
    {
        double sz = s.Size * k * (s.Baseline != 0 ? .66 : 1); var f = FontService.MakeFont(_fs.Get(_th.ResolveFont(s.Font), s.Bold, s.Italic), (float)sz); f.GetFontMetrics(out var m); return (f, m, sz);
    }

    void Do(double width, double k)
    {
        Lines.Clear(); BrokenWord = false; Width = width; Scale = k; double y = 0, maxW = 0; var num = new int[10]; double lsK = k < 1 ? Math.Max(.85, 1 - (1 - k) * .3) : 1;
        var cache = new Dictionary<TextStyle, (SKFont F, SKFontMetrics M, double Size)>();
        (SKFont F, SKFontMetrics M, double Size) G(TextStyle s) => cache.TryGetValue(s, out var c) ? c : cache[s] = Font(s, k);
        for (int pi = 0; pi < _b.Paragraphs.Count; pi++)
        {
            var p = _b.Paragraphs[pi]; if (pi > 0) y += p.SpaceBefore * k;
            string? bullet = null; int lv = Math.Clamp(p.Level, 0, 8);
            if (p.Bullet is BulletKind.Number or BulletKind.Letter)
            {
                num[lv] = num[lv] == 0 ? p.StartAt : num[lv] + 1; for (int i = lv + 1; i < 10; i++) num[i] = 0;
                bullet = p.Bullet == BulletKind.Number ? num[lv] + "." : (char)('a' + (num[lv] - 1) % 26) + ")";
            }
            else { for (int i = lv; i < 10; i++) num[i] = 0; if (p.Bullet == BulletKind.Char) bullet = p.BulletChar; }
            double left = p.LeftMargin * k, avail = Math.Max(4, width - left);
            // karakter bazında genişlikler
            var text = p.Text; int n = text.Length; var adv = new float[n]; var sty = new TextStyle[n]; var fnt = new SKFont[n]; int o = 0;
            foreach (var r in p.Runs)
            {
                var (f, _, _) = G(r.Style); var tf = f.Typeface;
                for (int i = 0; i < r.Text.Length; i++, o++)
                {
                    sty[o] = r.Style; char ch = r.Text[i]; if (ch == '\v') { fnt[o] = f; continue; }
                    int cp = ch; bool pair = char.IsHighSurrogate(ch) && i + 1 < r.Text.Length; if (pair) cp = char.ConvertToUtf32(ch, r.Text[i + 1]); else if (char.IsLowSurrogate(ch)) { fnt[o] = o > 0 ? fnt[o - 1] : f; continue; }
                    var uf = f; ushort g = f.GetGlyph(cp);
                    if (g == 0 && cp > 32 && _fs.Fallback(cp, r.Style.Bold) is { } fb) { uf = Fb(cache, r.Style, fb, f); g = uf.GetGlyph(cp); }
                    fnt[o] = uf; adv[o] = Width1(uf, g) + (float)(r.Style.Spacing * k);
                }
            }
            int s = 0; bool first = true;
            do
            {
                // satır sonunu bul
                double w = 0; int i = s, brk = -1; bool hard = false;
                for (; i < n; i++)
                {
                    char ch = text[i]; if (ch == '\v') { hard = true; break; }
                    if (_b.Wrap && w + adv[i] > avail + .01 && ch != ' ' && i > s) { if (brk > s) { i = brk; break; } if (w + adv[i] > avail * 1.04) { BrokenWord = true; break; } }
                    w += adv[i]; if (ch is ' ' or '-' or '–' or '—' or '/' && i + 1 < n && text[i + 1] != ' ') brk = i + 1;
                }
                int e = i; var ln = new Line { Para = pi, Start = s, End = hard ? e : e, Last = e >= n || hard };
                // ölçüler
                double asc = 0, desc = 0; var st0 = n > 0 ? null : p.EndStyle ?? new TextStyle();
                void M(TextStyle x) { var (_, m, _) = G(x with { Baseline = 0 }); double lead = Math.Max(0, m.Leading); asc = Math.Max(asc, -m.Ascent + lead / 2); desc = Math.Max(desc, m.Descent + lead / 2); }
                if (e == s) M(st0 ?? (s < n ? sty[s] : n > 0 ? sty[n - 1] : p.EndStyle ?? new())); for (int c = s; c < e; c++) if (c == s || !ReferenceEquals(sty[c], sty[c - 1])) M(sty[c]);
                double nat = asc + desc, lh = nat * p.LineSpacing * lsK; ln.Top = y; ln.Height = lh; ln.Ascent = asc; ln.Baseline = y + lh - desc - (p.LineSpacing > 1 ? 0 : 0);
                // sondaki boşlukları genişlikten düş
                int te = e; while (te > s && text[te - 1] == ' ') te--; double tw = 0; for (int c = s; c < te; c++) tw += adv[c]; ln.Width = tw;
                double extra = 0; int spaces = 0; if (p.Align == HAlign.Justify && !ln.Last) { for (int c = s; c < te; c++) if (text[c] == ' ') spaces++; if (spaces > 0) extra = Math.Max(0, avail - tw) / spaces; }
                double x = left + p.Align switch { HAlign.Center => (avail - tw) / 2, HAlign.Right => avail - tw, _ => 0 }; ln.X = x;
                if (first && bullet != null && n > 0)
                {
                    ln.Bullet = bullet; ln.BulletStyle = p.FirstStyle with { Color = p.BulletColor ?? p.FirstStyle.Color, Underline = false, Strike = false, Highlight = null, Spacing = 0 };
                    ln.BulletX = p.Align is HAlign.Left or HAlign.Justify ? left - p.Indent * k : x - p.Indent * k;
                }
                ln.CharX = new double[e - s + 1]; double cx = x; Frag? fr = null;
                for (int c = s; c < e; c++)
                {
                    ln.CharX[c - s] = cx; double a = adv[c] + (text[c] == ' ' ? extra : 0);
                    if (fr == null || !ReferenceEquals(fr.Font, fnt[c]) || !ReferenceEquals(fr.Style, sty[c]) || (extra > 0 && text[c - 1] == ' '))
                    { fr = new Frag { X = cx, Start = c, Style = sty[c], Font = fnt[c], BaselineShift = sty[c].Baseline == 0 ? 0 : -sty[c].Size * k * sty[c].Baseline / 100 }; ln.Frags.Add(fr); }
                    fr.Length++; fr.W += a; cx += a;
                }
                ln.CharX[^1] = cx;
                foreach (var f in ln.Frags) { f.Text = text.Substring(f.Start, f.Length); f.Adv = adv[f.Start..(f.Start + f.Length)]; }
                Lines.Add(ln); maxW = Math.Max(maxW, left + tw); y += lh; first = false; s = hard ? e + 1 : e;
                if (hard && s >= n) { s = n; if (e < n) { var (_, m2, _) = G(sty[n - 1]); double h2 = (-m2.Ascent + m2.Descent + m2.Leading) * p.LineSpacing * lsK; Lines.Add(new Line { Para = pi, Start = n, End = n, Top = y, Height = h2, Baseline = y + h2 - m2.Descent, Ascent = -m2.Ascent, X = left + p.Align switch { HAlign.Center => avail / 2, HAlign.Right => avail, _ => 0 }, Last = true }); Lines[^1].CharX = [Lines[^1].X]; y += h2; } break; }
            } while (s < n);
            y += p.SpaceAfter * k * (pi == _b.Paragraphs.Count - 1 ? 0 : 1);
        }
        ContentHeight = y; ContentWidth = maxW;
    }
    readonly Dictionary<(SKTypeface, float), SKFont> _fb = [];
    SKFont Fb(Dictionary<TextStyle, (SKFont F, SKFontMetrics M, double Size)> _, TextStyle s, SKTypeface t, SKFont like) => _fb.TryGetValue((t, like.Size), out var f) ? f : _fb[(t, like.Size)] = FontService.MakeFont((t, false, s.Italic), like.Size);
    static unsafe float Width1(SKFont f, ushort g) { Span<ushort> a = [g]; Span<float> w = stackalloc float[1]; f.GetGlyphWidths(a, w, Span<SKRect>.Empty); return w[0]; }

    // ---------- çizim ----------
    /// <param name="color">Dolu ise bütün metni bu renkle çizer (gölge için).</param>
    /// <param name="fraction">Daktilo efekti: gösterilecek metin oranı.</param>
    public void Draw(SKCanvas c, SKPaint? overridePaint = null, double fraction = 1)
    {
        int total = Lines.Sum(l => l.End - l.Start), shown = fraction >= 1 ? int.MaxValue : (int)(total * fraction), count = 0;
        foreach (var l in Lines)
        {
            if (count >= shown && shown != int.MaxValue) break;
            if (l.Bullet != null) { using var bp = overridePaint?.Clone() ?? Paint(l.BulletStyle!); DrawPlain(c, l.Bullet, l.BulletStyle!, l.BulletX, l.Baseline, bp); }
            foreach (var f in l.Frags)
            {
                if (count >= shown) break; int take = Math.Min(f.Length, shown == int.MaxValue ? f.Length : shown - count); count += f.Length;
                var t = take < f.Length ? f.Text[..take] : f.Text; if (t.Trim('\v').Length == 0) continue; float y = (float)(l.Baseline + f.BaselineShift);
                if (overridePaint == null && f.Style.Highlight is { } hl) { using var hp = new SKPaint { Color = new SKColor(hl.Resolve(_th)), IsAntialias = true }; c.DrawRect((float)f.X, (float)(l.Baseline - l.Ascent), (float)f.W, (float)(l.Height), hp); }
                using var p = overridePaint?.Clone() ?? Paint(f.Style);
                using (var b = new SKTextBlobBuilder())
                {
                    // hızlı ve PDF'te seçilebilir çizim: aynı satırda konumlu harfler
                    var glyphs = f.Font.Typeface.GetGlyphs(t); var run = b.AllocateHorizontalRun(f.Font, glyphs.Length, 0); var gs = run.GetGlyphSpan(); var ps = run.GetPositionSpan(); float x = (float)f.X; int gi = 0;
                    for (int i = 0; i < t.Length && gi < glyphs.Length; i++) { if (char.IsLowSurrogate(t[i])) continue; gs[gi] = glyphs[gi]; ps[gi++] = x; x += f.Adv[i]; }
                    using var blob = b.Build(); if (blob != null) c.DrawText(blob, 0, y, p);
                }
                float sz = f.Font.Size;
                if (f.Style.Underline || f.Style.Link != null) c.DrawRect((float)f.X, y + sz * .1f, (float)f.W, Math.Max(.6f, sz * .06f), p);
                if (f.Style.Strike) c.DrawRect((float)f.X, y - sz * .28f, (float)f.W, Math.Max(.6f, sz * .06f), p);
            }
        }
    }
    void DrawPlain(SKCanvas c, string t, TextStyle s, double x, double y, SKPaint p)
    {
        var f = Font(s, Scale).F; int cp = char.ConvertToUtf32(t, 0); if (f.GetGlyph(cp) == 0 && _fs.Fallback(cp, s.Bold) is { } fb) f = FontService.MakeFont((fb, false, false), f.Size);
        using var b = SKTextBlob.Create(t, f); if (b != null) c.DrawText(b, (float)x, (float)y, p);
    }
    SKPaint Paint(TextStyle s) => new() { Color = new SKColor((s.Link != null && s.Color == (ColorRef)"text" ? (ColorRef)"link" : s.Color).Resolve(_th)), IsAntialias = true };

    // ---------- imleç ve seçim ----------
    public TextPos HitTest(double x, double y)
    {
        if (Lines.Count == 0) return default;
        var l = Lines.FirstOrDefault(q => y < q.Top + q.Height) ?? Lines[^1]; return new(l.Para, NearestInLine(l, x));
    }
    int NearestInLine(Line l, double x)
    {
        int best = 0; double bd = double.MaxValue; for (int i = 0; i < l.CharX.Length; i++) { double d = Math.Abs(l.CharX[i] - x); if (d < bd) { bd = d; best = i; } }
        int o = l.Start + best; if (best == l.CharX.Length - 1 && !l.Last && best > 0) o--; // kaydırılmış satırın sonu
        var t = _b.Paragraphs[l.Para].Text; if (o > 0 && o < t.Length && char.IsLowSurrogate(t[o])) o++; return o;
    }
    public Line LineOf(TextPos p) { Line? r = null; foreach (var l in Lines) if (l.Para == p.Para && p.Offset >= l.Start) r = l; return r ?? Lines[0]; }
    public (double X, double Top, double H) Caret(TextPos p) { var l = LineOf(p); int i = Math.Clamp(p.Offset - l.Start, 0, l.CharX.Length - 1); return (l.CharX[i], l.Baseline - l.Ascent, Math.Min(l.Height, l.Ascent * 1.25)); }
    public TextPos MoveVertical(TextPos p, int dir, double x)
    {
        int i = Lines.IndexOf(LineOf(p)) + dir; if (i < 0) return new(0, 0); if (i >= Lines.Count) return _b.End; return new(Lines[i].Para, NearestInLine(Lines[i], x));
    }
    public IEnumerable<Rect> Selection(TextPos a, TextPos b)
    {
        if (b < a) (a, b) = (b, a);
        foreach (var l in Lines)
        {
            if (l.Para < a.Para || l.Para > b.Para) continue; int s = l.Para == a.Para ? Math.Max(a.Offset, l.Start) : l.Start, e = l.Para == b.Para ? Math.Min(b.Offset, l.End) : l.End; if (e < s) continue;
            double x0 = l.CharX[Math.Clamp(s - l.Start, 0, l.CharX.Length - 1)], x1 = l.CharX[Math.Clamp(e - l.Start, 0, l.CharX.Length - 1)]; bool eol = l.Para < b.Para && e == l.End; if (x1 - x0 < .1 && !eol) continue;
            yield return new(x0, l.Top, Math.Max(x1 - x0, 0) + (eol ? 5 : 0), l.Height);
        }
    }
}
