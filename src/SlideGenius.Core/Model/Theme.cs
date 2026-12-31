using System.Text.Json.Serialization;

namespace SlideGenius.Core.Model;

/// <summary>Renk paleti, yazı tipleri ve varsayılan stiller.</summary>
public sealed class Theme
{
    public string Id { get; set; } = "varsayilan";
    public string Name { get; set; } = "SlideGenius";
    public string Bg { get; set; } = "#FFFFFF";
    public string Text { get; set; } = "#1B1F2A";
    public string Bg2 { get; set; } = "#F2F4F8";
    public string Text2 { get; set; } = "#5B6475";
    public string[] Accents { get; set; } = ["#3D5AFE", "#00B8A9", "#FFB400", "#F6416C", "#7C4DFF", "#26A7DE"];
    public string Link { get; set; } = "#3D5AFE";
    public string HeadingFont { get; set; } = "Poppins";
    public string BodyFont { get; set; } = "Inter";
    /// <summary>Yeni slaytların ve "tema arka planı" kullananların zemini.</summary>
    public Fill Background { get; set; } = Fill.Solid("bg");
    public Fill ShapeFill { get; set; } = Fill.Solid("accent1");
    public Stroke? ShapeStroke { get; set; }
    public double TitleSize { get; set; } = 36;
    public double SubtitleSize { get; set; } = 20;
    public double BodySize { get; set; } = 18;
    public bool TitleBold { get; set; } = true;
    /// <summary>Boşsa grafikler vurgu renklerini kullanır.</summary>
    public List<ColorRef> ChartColors { get; set; } = [];

    public uint GetSlot(string slot) => Hex(slot switch
    {
        "bg" => Bg, "text" => Text, "bg2" => Bg2, "text2" => Text2, "link" => Link,
        _ when slot.StartsWith("accent") && slot.Length == 7 => Accents[Math.Clamp(slot[6] - '1', 0, Accents.Length - 1)],
        _ => Text
    });
    public void SetSlot(string slot, string hex)
    {
        switch (slot)
        {
            case "bg": Bg = hex; break; case "text": Text = hex; break; case "bg2": Bg2 = hex; break; case "text2": Text2 = hex; break;
            case "link": Link = hex; break;
            default: Accents[Math.Clamp(slot[6] - '1', 0, 5)] = hex; break;
        }
    }
    static uint Hex(string h) => uint.TryParse(h.TrimStart('#'), System.Globalization.NumberStyles.HexNumber, null, out var v) ? v & 0xFFFFFF : 0;
    public string ResolveFont(string f) => f switch { "+h" => HeadingFont, "+b" => BodyFont, "" => BodyFont, _ => f };
    [JsonIgnore] public bool IsDark => ColorMath.Luminance(GetSlot("bg")) < .2;
    public ColorRef ChartColor(int i) => ChartColors.Count > 0 ? ChartColors[i % ChartColors.Count]
        : new ColorRef("accent" + (i % 6 + 1), 0, i / 6 % 2 == 1 ? 35 : 0, 100);
    public Theme Clone() => Json.Clone(this);
}

public enum FillKind { None, Solid, Gradient, Image }
public sealed record GradientStop(ColorRef Color, double Pos);

public sealed class Fill
{
    public FillKind Kind { get; set; }
    public ColorRef Color { get; set; } = ColorRef.White;
    public List<GradientStop>? Stops { get; set; }
    /// <summary>Derece; 0 soldan sağa, 90 yukarıdan aşağıya.</summary>
    public double Angle { get; set; }
    public bool Radial { get; set; }
    public string? MediaId { get; set; }
    /// <summary>Görsel dolgunun opaklığı (0-100).</summary>
    public int ImageAlpha { get; set; } = 100;

    public static Fill None => new();
    public static Fill Solid(ColorRef c) => new() { Kind = FillKind.Solid, Color = c };
    public static Fill Gradient(ColorRef a, ColorRef b, double angle = 90) => new() { Kind = FillKind.Gradient, Angle = angle, Color = a, Stops = [new(a, 0), new(b, 1)] };
    public static Fill Image(string mediaId, int alpha = 100) => new() { Kind = FillKind.Image, MediaId = mediaId, ImageAlpha = alpha };
    public Fill Clone() => new() { Kind = Kind, Color = Color, Stops = Stops?.ToList(), Angle = Angle, Radial = Radial, MediaId = MediaId, ImageAlpha = ImageAlpha };
}

public enum DashKind { Solid, Dash, Dot, DashDot, LongDash }
public sealed class Stroke
{
    public ColorRef Color { get; set; } = "text";
    public double Width { get; set; } = 1;
    public DashKind Dash { get; set; }
    public Stroke() { }
    public Stroke(ColorRef c, double w, DashKind d = DashKind.Solid) { Color = c; Width = w; Dash = d; }
    public Stroke Clone() => new(Color, Width, Dash);
}
public sealed class Shadow
{
    public ColorRef Color { get; set; } = "#000000@30";
    public double Blur { get; set; } = 12;
    public double Distance { get; set; } = 4;
    public double Angle { get; set; } = 90;
    public static Shadow Soft => new() { Color = "#0B1020@16", Blur = 18, Distance = 5 };
}
