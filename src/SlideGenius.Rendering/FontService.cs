using System.Collections.Concurrent;
using SkiaSharp;

namespace SlideGenius.Rendering;

/// <summary>Uygulamayla gelen ve Windows'ta kurulu yazı tiplerini yönetir.</summary>
public sealed class FontService
{
    public static FontService Default { get; } = new();
    readonly ConcurrentDictionary<string, SKTypeface> _bundled = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<(string, bool, bool), (SKTypeface Tf, bool FakeBold, bool FakeItalic)> _cache = new();
    readonly ConcurrentDictionary<(int, bool), SKTypeface?> _fallback = new();
    HashSet<string>? _system; string[]? _families;
    public IReadOnlyCollection<string> BundledFamilies { get; private set; } = [];
    public Dictionary<string, List<string>> BundledFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void LoadFolder(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.EnumerateFiles(dir, "*.ttf"))
        {
            var tf = SKTypeface.FromFile(f); if (tf == null) continue;
            _bundled[Key(tf.FamilyName, tf.IsBold, tf.IsItalic)] = tf;
            if (!BundledFiles.TryGetValue(tf.FamilyName, out var l)) BundledFiles[tf.FamilyName] = l = []; l.Add(f);
        }
        BundledFamilies = BundledFiles.Keys.Order().ToArray(); _cache.Clear(); _families = null;
    }
    // aynı ölçüde özgür karşılıklar
    static readonly Dictionary<string, string[]> Alias = new(StringComparer.OrdinalIgnoreCase) { ["Calibri"] = ["Carlito"], ["Calibri Light"] = ["Calibri", "Carlito"], ["Aptos"] = ["Segoe UI", "Calibri", "Carlito"], ["Aptos Display"] = ["Segoe UI", "Calibri", "Carlito"], ["Cambria"] = ["Caladea"], ["Arial"] = ["Liberation Sans"], ["Helvetica"] = ["Arial", "Liberation Sans"], ["Times New Roman"] = ["Liberation Serif"], ["Courier New"] = ["Liberation Mono"], ["Century Gothic"] = ["URW Gothic", "Poppins"] };
    static string Key(string f, bool b, bool i) => $"{f}|{b}|{i}";
    HashSet<string> SystemSet => _system ??= SKFontManager.Default.FontFamilies.ToHashSet(StringComparer.OrdinalIgnoreCase);
    public string[] Families => _families ??= BundledFamilies.Concat(SystemSet).Where(f => !f.StartsWith('@') && !f.StartsWith('.')).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
    public bool IsInstalled(string family) => SystemSet.Contains(family);
    public bool IsAvailable(string family) => BundledFiles.ContainsKey(family) || SystemSet.Contains(family);
    public bool IsBundledOnly(string family) => BundledFiles.ContainsKey(family) && !SystemSet.Contains(family);

    public (SKTypeface Tf, bool FakeBold, bool FakeItalic) Get(string family, bool bold, bool italic) => _cache.GetOrAdd((family, bold, italic), k =>
    {
        foreach (var (b, i) in new[] { (bold, italic), (bold, false), (false, italic), (false, false) })
            if (_bundled.TryGetValue(Key(family, b, i), out var t)) return (t, bold && !b, italic && !i);
        var s = SKTypeface.FromFamilyName(family, bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        if (s != null && (SystemSet.Contains(family) || string.Equals(s.FamilyName, family, StringComparison.OrdinalIgnoreCase))) return (s, bold && s.FontWeight < 600, italic && !s.IsItalic);
        if (Alias.TryGetValue(family, out var al)) foreach (var q in al) if (SystemSet.Contains(q)) return Get(q, bold, italic);
        if (family != "Inter" && _bundled.ContainsKey(Key("Inter", false, false))) return Get("Inter", bold, italic);
        return (s ?? SKTypeface.Default, false, false);
    });
    public SKTypeface? Fallback(int codepoint, bool bold) => _fallback.GetOrAdd((codepoint, bold), k =>
    {
        foreach (var f in new[] { "Inter", "Plus Jakarta Sans" }) { var t = Get(f, bold, false).Tf; if (t.GetGlyph(codepoint) != 0) return t; }
        return SKFontManager.Default.MatchCharacter(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal, null, codepoint);
    });
    public static SKFont MakeFont((SKTypeface Tf, bool FakeBold, bool FakeItalic) t, float size)
        => new(t.Tf, size) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias, Embolden = t.FakeBold, SkewX = t.FakeItalic ? -.21f : 0 };
}
