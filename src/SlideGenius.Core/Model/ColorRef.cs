using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlideGenius.Core.Model;

/// <summary>
/// Temaya bağlı ya da sabit renk. Metin biçimi: "accent1", "accent1+40" (%40 açık), "accent1-25" (%25 koyu),
/// "#1A2B3C", hepsinin sonuna "@60" eklenince %60 opaklık.
/// Tema değişince slot kullanan renkler kendiliğinden yeni temaya uyar.
/// </summary>
[JsonConverter(typeof(ColorRefConverter))]
public readonly record struct ColorRef(string? Slot, uint Rgb, int Tint, int Alpha)
{
    public static readonly string[] Slots = ["bg", "text", "bg2", "text2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "link"];
    public static readonly ColorRef Transparent = new(null, 0xFFFFFF, 0, 0);
    public static readonly ColorRef Black = new(null, 0, 0, 100);
    public static readonly ColorRef White = new(null, 0xFFFFFF, 0, 100);

    public static implicit operator ColorRef(string s) => Parse(s);
    public bool IsTheme => Slot != null;
    public ColorRef WithAlpha(int a) => this with { Alpha = Math.Clamp(a, 0, 100) };

    public static ColorRef Parse(string s) => TryParse(s, out var c) ? c : throw new FormatException($"Geçersiz renk: {s}");

    public static bool TryParse(string? s, out ColorRef c)
    {
        c = Black;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim(); int alpha = 100, tint = 0;
        int at = s.IndexOf('@');
        if (at >= 0) { if (!int.TryParse(s.AsSpan(at + 1), out alpha)) return false; s = s[..at]; }
        if (s.StartsWith('#') || (s.Length is 6 && !Slots.Contains(s)))
        {
            var h = s.TrimStart('#');
            if (h.Length == 3) h = string.Concat(h.Select(x => $"{x}{x}"));
            if (h.Length == 8) { alpha = (int)Math.Round(Convert.ToInt32(h[..2], 16) / 2.55); h = h[2..]; }
            if (h.Length != 6 || !uint.TryParse(h, NumberStyles.HexNumber, null, out var rgb)) return false;
            c = new(null, rgb, 0, Math.Clamp(alpha, 0, 100)); return true;
        }
        int p = s.IndexOfAny(['+', '-']);
        if (p > 0) { if (!int.TryParse(s.AsSpan(p), out tint)) return false; s = s[..p]; }
        if (!Slots.Contains(s)) return false;
        c = new(s, 0, Math.Clamp(tint, -100, 100), Math.Clamp(alpha, 0, 100)); return true;
    }

    public override string ToString()
    {
        var b = Slot != null ? Slot + (Tint == 0 ? "" : Tint.ToString("+0;-0", CultureInfo.InvariantCulture)) : "#" + Rgb.ToString("X6");
        return Alpha == 100 ? b : $"{b}@{Alpha}";
    }

    /// <summary>Temadaki gerçek renge çevirir (0xAARRGGBB).</summary>
    public uint Resolve(Theme t)
    {
        uint rgb = Slot == null ? Rgb : ColorMath.ApplyTint(t.GetSlot(Slot), Tint);
        return ((uint)Math.Round(Alpha * 2.55) << 24) | (rgb & 0xFFFFFF);
    }
}

public sealed class ColorRefConverter : JsonConverter<ColorRef>
{
    public override ColorRef Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => ColorRef.TryParse(r.GetString(), out var c) ? c : ColorRef.Black;
    public override void Write(Utf8JsonWriter w, ColorRef v, JsonSerializerOptions o) => w.WriteStringValue(v.ToString());
}

public static class ColorMath
{
    /// <summary>PowerPoint'in lumMod/lumOff hesabının aynısı.</summary>
    public static uint ApplyTint(uint rgb, int tint)
    {
        if (tint == 0) return rgb;
        ToHsl(rgb, out var h, out var s, out var l);
        l = tint > 0 ? l * (100 - tint) / 100.0 + tint / 100.0 : l * (100 + tint) / 100.0;
        return FromHsl(h, s, Math.Clamp(l, 0, 1));
    }
    public static void ToHsl(uint rgb, out double h, out double s, out double l)
    {
        double r = ((rgb >> 16) & 255) / 255.0, g = ((rgb >> 8) & 255) / 255.0, b = (rgb & 255) / 255.0;
        double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
        l = (mx + mn) / 2; h = 0; s = 0;
        if (d < 1e-9) return;
        s = l > .5 ? d / (2 - mx - mn) : d / (mx + mn);
        h = mx == r ? (g - b) / d + (g < b ? 6 : 0) : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h /= 6;
    }
    public static uint FromHsl(double h, double s, double l)
    {
        double r, g, b;
        if (s <= 0) r = g = b = l;
        else
        {
            double q = l < .5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            r = Hue(p, q, h + 1 / 3.0); g = Hue(p, q, h); b = Hue(p, q, h - 1 / 3.0);
        }
        return ((uint)Math.Round(r * 255) << 16) | ((uint)Math.Round(g * 255) << 8) | (uint)Math.Round(b * 255);
        static double Hue(double p, double q, double t)
        {
            if (t < 0) t++; if (t > 1) t--;
            return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < .5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p;
        }
    }
    public static double Luminance(uint rgb)
    {
        static double C(double c) { c /= 255; return c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        return .2126 * C((rgb >> 16) & 255) + .7152 * C((rgb >> 8) & 255) + .0722 * C(rgb & 255);
    }
    /// <summary>WCAG kontrast oranı.</summary>
    public static double Contrast(uint a, uint b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
    public static uint Blend(uint fg, uint bg, double a)
    {
        uint M(int s) => (uint)Math.Round(((fg >> s) & 255) * a + ((bg >> s) & 255) * (1 - a));
        return (M(16) << 16) | (M(8) << 8) | M(0);
    }
}
