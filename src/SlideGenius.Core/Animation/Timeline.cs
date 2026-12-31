using SlideGenius.Core.Model;

namespace SlideGenius.Core.Animation;

/// <summary>GroupMs: birlikte başlayan kümenin adım içindeki başlangıcı.</summary>
public sealed record TimedAnimation(ElementAnimation Anim, int StartMs, int EndMs, int GroupMs);
public sealed class AnimationStep
{
    /// <summary>false: slayt açılınca kendiliğinden başlar.</summary>
    public bool OnClick { get; init; }
    public List<TimedAnimation> Items { get; } = [];
    public int DurationMs => Items.Count == 0 ? 0 : Items.Max(i => i.EndMs);
}

/// <summary>Bir nesnenin belli andaki animasyon durumu.</summary>
public struct AnimState
{
    public bool Visible; public double Opacity, Dx, Dy, Scale, Rotation, Clip, TextFraction; public Dir ClipDir;
    public static AnimState Default => new() { Visible = true, Opacity = 1, Scale = 1, Clip = 1, TextFraction = 1 };
    public readonly bool IsDefault => Visible && Opacity == 1 && Dx == 0 && Dy == 0 && Scale == 1 && Rotation == 0 && Clip == 1 && TextFraction == 1;
}

/// <summary>
/// Animasyon listesini PowerPoint kurallarıyla tıklama adımlarına ve zamanlara çevirir.
/// Oynatıcı, zaman çizelgesi paneli ve PPTX yazıcısı aynı sonucu kullanır.
/// </summary>
public sealed class AnimationTimeline
{
    public List<AnimationStep> Steps { get; } = [];
    readonly Slide _slide; readonly double _sw, _sh;
    readonly Dictionary<string, SlideElement> _els;

    public AnimationTimeline(Slide slide, double slideW, double slideH)
    {
        _slide = slide; _sw = slideW; _sh = slideH; _els = slide.Elements.ToDictionary(e => e.Id);
        AnimationStep? cur = null; int gs = 0, ge = 0;
        foreach (var a in slide.Animations.Where(a => _els.ContainsKey(a.TargetId)))
        {
            if (a.Trigger == AnimTrigger.OnClick || cur == null)
            {
                bool click = a.Trigger == AnimTrigger.OnClick;
                Steps.Add(cur = new AnimationStep { OnClick = click }); gs = ge = 0;
            }
            else if (a.Trigger == AnimTrigger.AfterPrevious) gs = ge;
            int s = gs + a.DelayMs, e = s + a.DurationMs * Math.Max(1, a.Repeat);
            cur.Items.Add(new(a, s, e, gs)); ge = Math.Max(ge, e);
        }
    }
    /// <summary>Otomatik başlayan ilk adım var mı?</summary>
    public bool StartsAutomatically => Steps.Count > 0 && !Steps[0].OnClick;
    public int ClickCount => Steps.Count(s => s.OnClick);

    /// <param name="step">Oynayan adım (-1: hiçbiri başlamadı). Öncekiler bitmiş sayılır.</param>
    public Dictionary<string, AnimState> Evaluate(int step, double ms)
    {
        var st = new Dictionary<string, AnimState>(); var seen = new HashSet<string>();
        foreach (var a in Steps.SelectMany(s => s.Items).Select(i => i.Anim))
            if (seen.Add(a.TargetId)) { var d = AnimState.Default; if (FirstVisibility(a.TargetId) == AnimCategory.Entrance) d.Visible = false; st[a.TargetId] = d; }
        for (int i = 0; i < Steps.Count && i <= step; i++)
            foreach (var it in Steps[i].Items)
            {
                double t = i < step ? (it.Anim.Repeat == 0 ? ms + 1e6 : double.MaxValue) : ms;
                if (t < it.StartMs) continue;
                var s = st[it.Anim.TargetId]; Apply(it, t, ref s); st[it.Anim.TargetId] = s;
            }
        return st;
    }
    AnimCategory? FirstVisibility(string id) => _slide.Animations.FirstOrDefault(a => a.TargetId == id && a.Category is AnimCategory.Entrance or AnimCategory.Exit && a.TargetId == id)?.Category;

    static double Ease(double t) => 1 - Math.Pow(1 - t, 3);
    static double InOut(double t) => t < .5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;

    void Apply(TimedAnimation it, double ms, ref AnimState s)
    {
        var a = it.Anim; double dur = Math.Max(1, a.DurationMs), el = ms - it.StartMs; bool done = a.Repeat != 0 && ms >= it.EndMs;
        double t = done ? 1 : Math.Min(1, el % dur / dur); if (a.DurationMs <= 0) { t = 1; done = true; }
        var e = _els[a.TargetId]; var b = e.VisualBounds();
        if (a.Category is AnimCategory.Entrance or AnimCategory.Exit)
        {
            bool exit = a.Category == AnimCategory.Exit;
            if (exit && done) { s.Visible = false; return; }
            s.Visible = true;
            double k = exit ? 1 - InOut(t) : Ease(t), lin = exit ? 1 - t : t;
            switch (a.Effect)
            {
                case AnimEffect.Appear: if (exit) s.Visible = false; break;
                case AnimEffect.Fade: s.Opacity *= lin; break;
                case AnimEffect.Zoom: s.Scale *= Math.Max(.001, k); break;
                case AnimEffect.Wipe: s.Clip = lin; s.ClipDir = a.Direction; break;
                case AnimEffect.Float: s.Opacity *= lin; s.Dy += (1 - k) * _sh * .1 * (a.Direction == Dir.Up ? -1 : 1); break;
                case AnimEffect.Typewriter: s.TextFraction = lin; break;
                case AnimEffect.Bounce: s.Dy -= (1 - Bounce(exit ? 1 - t : t)) * (b.B + 20); break;
                default:
                    var (dx, dy) = a.Direction switch { Dir.Left => (-(b.R + 5), 0d), Dir.Right => (_sw - b.X + 5, 0), Dir.Up => (0, -(b.B + 5)), _ => (0, _sh - b.Y + 5) };
                    s.Dx += dx * (1 - k); s.Dy += dy * (1 - k); break;
            }
        }
        else if (a.Category == AnimCategory.Motion) { double k = InOut(t); s.Dx += a.Dx * k; s.Dy += a.Dy * k; }
        else switch (a.Effect)
            {
                case AnimEffect.Spin: s.Rotation += (a.Amount == 120 ? 360 : a.Amount) * t; break;
                case AnimEffect.GrowShrink: s.Scale *= 1 + (a.Amount / 100 - 1) * InOut(t); break;
                case AnimEffect.Fade: s.Opacity *= 1 - .65 * Math.Sin(t * Math.PI); break;
                default: if (!done) s.Scale *= 1 + .08 * Math.Sin(t * Math.PI); break; // Pulse
            }
    }
    static double Bounce(double t)
    {
        const double n = 7.5625, d = 2.75;
        if (t < 1 / d) return n * t * t; if (t < 2 / d) { t -= 1.5 / d; return n * t * t + .75; }
        if (t < 2.5 / d) { t -= 2.25 / d; return n * t * t + .9375; } t -= 2.625 / d; return n * t * t + .984375;
    }

    /// <summary>Kategoride seçilebilecek efektler.</summary>
    public static AnimEffect[] EffectsFor(AnimCategory c) => c switch
    {
        AnimCategory.Entrance => [AnimEffect.Appear, AnimEffect.Fade, AnimEffect.Slide, AnimEffect.Zoom, AnimEffect.Float, AnimEffect.Wipe, AnimEffect.Typewriter, AnimEffect.Bounce],
        AnimCategory.Exit => [AnimEffect.Appear, AnimEffect.Fade, AnimEffect.Slide, AnimEffect.Zoom, AnimEffect.Float, AnimEffect.Wipe],
        AnimCategory.Emphasis => [AnimEffect.Pulse, AnimEffect.Spin, AnimEffect.GrowShrink, AnimEffect.Fade],
        _ => [AnimEffect.Path]
    };
    public static string NameOf(AnimEffect e, AnimCategory c) => e switch
    {
        AnimEffect.Appear => c == AnimCategory.Exit ? "Kaybol" : "Belir", AnimEffect.Fade => c == AnimCategory.Emphasis ? "Soluklaş" : "Solma", AnimEffect.Slide => "Kayma", AnimEffect.Zoom => "Yakınlaşma",
        AnimEffect.Float => "Süzülme", AnimEffect.Wipe => "Silme", AnimEffect.Pulse => "Nabız", AnimEffect.Spin => "Döndür", AnimEffect.GrowShrink => "Büyüt/Küçült",
        AnimEffect.Path => "Hareket yolu", AnimEffect.Typewriter => "Daktilo", _ => "Zıplama"
    };
    public static bool HasDirection(AnimEffect e) => e is AnimEffect.Slide or AnimEffect.Wipe or AnimEffect.Float;
}
