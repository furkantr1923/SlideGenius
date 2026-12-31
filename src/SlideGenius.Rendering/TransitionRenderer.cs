using SkiaSharp;
using SlideGenius.Core.Animation;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

/// <summary>Slayt geçişlerini çizer; editör önizlemesi ve sunum modu ortak kullanır.</summary>
public static class TransitionRenderer
{
    static double Ease(double t) => t < .5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    public static void Draw(SKCanvas c, SlideRenderer r, Presentation d, Slide? from, Slide to, double t, IReadOnlyDictionary<string, AnimState>? toState, IReadOnlyDictionary<string, AnimState>? fromState)
    {
        t = Math.Clamp(t, 0, 1); float W = (float)d.Width, H = (float)d.Height, e = (float)Ease(t); void Old() { if (from != null) r.DrawSlide(c, from, fromState); else c.Clear(SKColors.Black); } void New() => r.DrawSlide(c, to, toState); var tr = to.Transition; var (dx, dy) = tr.Direction switch { Dir.Left => (-1f, 0f), Dir.Right => (1f, 0f), Dir.Up => (0f, -1f), _ => (0f, 1f) };
        c.Save(); c.ClipRect(new(0, 0, W, H));
        switch (tr.Kind)
        {
            case TransitionKind.Fade: Old(); Layer(t, New); break;
            case TransitionKind.Push: c.Save(); c.Translate(dx * W * e, dy * H * e); Old(); c.Restore(); c.Save(); c.Translate(dx * W * (e - 1), dy * H * (e - 1)); New(); c.Restore(); break;
            case TransitionKind.Wipe: Old(); c.Save(); c.ClipRect(tr.Direction switch { Dir.Left => new(W * (1 - e), 0, W, H), Dir.Right => new(0, 0, W * e, H), Dir.Up => new(0, H * (1 - e), W, H), _ => new(0, 0, W, H * e) }); New(); c.Restore(); break;
            case TransitionKind.Split: Old(); c.Save(); c.ClipRect(tr.Direction is Dir.Up or Dir.Down ? new(0, H / 2 * (1 - e), W, H / 2 * (1 + e)) : new(W / 2 * (1 - e), 0, W / 2 * (1 + e), H)); New(); c.Restore(); break;
            case TransitionKind.Zoom: Old(); c.Save(); c.Scale(Math.Max(.001f, e), Math.Max(.001f, e), W / 2, H / 2); New(); c.Restore(); break;
            case TransitionKind.Morph when from != null: Morph(); break;
            default: New(); break;
        }
        c.Restore();
        void Layer(double a, Action f) { using var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)(a * 255)) }; c.SaveLayer(p); f(); c.Restore(); }
        void Morph()
        {
            r.DrawBackground(c, from!); Layer(t, () => r.DrawBackground(c, to)); static string K(SlideElement x) => x.MorphKey ?? x.Id; var old = from!.Elements.Where(x => !x.Hidden && Vis(fromState, x)).GroupBy(K).ToDictionary(g => g.Key, g => g.First()); var keys = to.Elements.Select(K).ToHashSet();
            foreach (var x in old.Values.Where(x => !keys.Contains(K(x)))) { var s = AnimState.Default; s.Opacity = Math.Max(0, 1 - 2 * t); r.DrawElement(c, x, s); }
            foreach (var x in to.Elements.Where(x => !x.Hidden && Vis(toState, x)))
            {
                if (!old.TryGetValue(K(x), out var o) || o.GetType() != x.GetType()) { var s = AnimState.Default; s.Opacity = Math.Max(0, 2 * t - 1); r.DrawElement(c, x, s); continue; }
                double L(double a, double b) => a + (b - a) * e; double ra = o.Rotation, rb = x.Rotation; if (rb - ra > 180) ra += 360; else if (ra - rb > 180) rb += 360; var box = new Rect(L(o.X, x.X), L(o.Y, x.Y), L(o.W, x.W), L(o.H, x.H)); SlideElement At(SlideElement z) { var k = Json.Clone(z); k.SetBounds(box); if (k is not ConnectorElement) k.Rotation = L(ra, rb); k.Opacity = L(o.Opacity, x.Opacity); if (z is ShapeElement zs && k is ShapeElement ks && zs.H > 0) { double f = o is ShapeElement os && !os.Text.IsEmpty && !((ShapeElement)x).Text.IsEmpty ? L(os.Text.Paragraphs[0].FirstStyle.Size, ((ShapeElement)x).Text.Paragraphs[0].FirstStyle.Size) / zs.Text.Paragraphs[0].FirstStyle.Size : 1; if (Math.Abs(f - 1) > .001) ks.ScaleContent(f); } return k; }
                var p = At(x); if (Json.To(p) != Json.To(At(o)) && t < 1) { var q = At(o); q.Opacity *= 1 - t; r.DrawElement(c, q, AnimState.Default); p.Opacity *= t < .5 ? 2 * t : 1; } r.DrawElement(c, p, AnimState.Default);
            }
        }
        static bool Vis(IReadOnlyDictionary<string, AnimState>? s, SlideElement x) => s == null || !s.TryGetValue(x.Id, out var a) || a.Visible;
    }
}
