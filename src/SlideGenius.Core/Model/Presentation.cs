using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlideGenius.Core.Model;

public enum TransitionKind { None, Fade, Push, Wipe, Split, Zoom, Morph }
public enum Dir { Left, Right, Up, Down }
public sealed class Transition
{
    public TransitionKind Kind { get; set; }
    public Dir Direction { get; set; } = Dir.Left;
    public int DurationMs { get; set; } = 700;
    public bool OnClick { get; set; } = true;
    /// <summary>Doluysa bu süre sonunda kendiliğinden geçer.</summary>
    public int? AutoAfterMs { get; set; }
    public Transition Clone() => (Transition)MemberwiseClone();
}

public enum AnimCategory { Entrance, Exit, Emphasis, Motion }
public enum AnimEffect { Appear, Fade, Slide, Zoom, Float, Wipe, Pulse, Spin, GrowShrink, Path, Typewriter, Bounce }
public enum AnimTrigger { OnClick, WithPrevious, AfterPrevious }
public sealed class ElementAnimation
{
    public string Id { get; set; } = SlideElement.NewId();
    public string TargetId { get; set; } = "";
    public AnimCategory Category { get; set; }
    public AnimEffect Effect { get; set; } = AnimEffect.Fade;
    public Dir Direction { get; set; } = Dir.Down;
    public int DurationMs { get; set; } = 500;
    public int DelayMs { get; set; }
    public AnimTrigger Trigger { get; set; }
    /// <summary>1 = bir kez, 0 = slayt sonuna kadar.</summary>
    public int Repeat { get; set; } = 1;
    /// <summary>Hareket yolu (pt).</summary>
    public double Dx { get; set; } = 150;
    public double Dy { get; set; }
    /// <summary>Büyüt/küçült yüzdesi, döndürmede derece.</summary>
    public double Amount { get; set; } = 120;
    /// <summary>PowerPoint'te karşılığı olmayan, yalnız SlideGenius'ta oynayan efekt.</summary>
    [JsonIgnore] public bool EditorOnly => Effect is AnimEffect.Typewriter or AnimEffect.Bounce;
}

public sealed class Slide
{
    public string Id { get; set; } = SlideElement.NewId();
    public string Name { get; set; } = "";
    /// <summary>Boşsa tema arka planı.</summary>
    public Fill? Background { get; set; }
    public List<SlideElement> Elements { get; set; } = [];
    public string Notes { get; set; } = "";
    public bool Hidden { get; set; }
    public Transition Transition { get; set; } = new();
    public List<ElementAnimation> Animations { get; set; } = [];
    /// <summary>Doluysa bu slaytta yeni bir bölüm başlar.</summary>
    public string? SectionStart { get; set; }
    public string? LayoutId { get; set; }

    public IEnumerable<SlideElement> AllElements() => Elements.SelectMany(e => e.SelfAndDescendants());
    public SlideElement? Find(string id) => AllElements().FirstOrDefault(e => e.Id == id);
    /// <summary>Nesnenin bulunduğu liste (slayt veya grup).</summary>
    public List<SlideElement>? ContainerOf(string id)
    {
        if (Elements.Any(e => e.Id == id)) return Elements;
        return AllElements().OfType<GroupElement>().FirstOrDefault(g => g.Children.Any(c => c.Id == id))?.Children;
    }
    [JsonIgnore] public string Title =>
        AllElements().OfType<ShapeElement>().FirstOrDefault(s => s.Role == TextRole.Title && !s.Text.IsEmpty)?.Text.PlainText.Replace('\n', ' ')
        ?? AllElements().OfType<ShapeElement>().Where(s => !s.Text.IsEmpty).OrderByDescending(s => s.Text.Paragraphs[0].FirstStyle.Size).FirstOrDefault()?.Text.PlainText.Split('\n')[0] ?? "";

    /// <summary>Tam kopya. freshIds=true ise yeni kimlik verir, animasyon ve bağlantıları yeni kimliklere taşır.</summary>
    public Slide Clone(bool freshIds)
    {
        var s = Json.Clone(this);
        if (!freshIds) return s;
        s.Id = SlideElement.NewId();
        foreach (var e in s.AllElements()) e.MorphKey ??= e.Id;
        foreach (var e in AllElements()) e.MorphKey ??= e.Id;
        ElementOps.FreshIds(s.Elements, s.Animations);
        foreach (var a in s.Animations) a.Id = SlideElement.NewId();
        return s;
    }
}

public enum MediaKind { Image, Video, Audio, Other }
public sealed class MediaAsset
{
    public string Id { get; set; } = SlideElement.NewId();
    public string FileName { get; set; } = "";
    public MediaKind Kind { get; set; }
    /// <summary>Küçük harf, noktasız uzantı.</summary>
    public string Ext { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Doluysa dosya projeye gömülmez, bu yoldan okunur.</summary>
    public string? LinkedPath { get; set; }
}

public sealed class PresentationSettings
{
    public bool ShowSlideNumbers { get; set; }
    public bool HideNumberOnFirst { get; set; } = true;
    public string Footer { get; set; } = "";
    public bool Loop { get; set; }
    public string Language { get; set; } = "tr-TR";
}

public sealed class Presentation
{
    public const int CurrentFormat = 1;
    public int Format { get; set; } = CurrentFormat;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Adsız sunum";
    public string Author { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime Modified { get; set; } = DateTime.UtcNow;
    public double Width { get; set; } = 960;
    public double Height { get; set; } = 540;
    public Theme Theme { get; set; } = new();
    public List<Slide> Slides { get; set; } = [];
    public List<MediaAsset> Media { get; set; } = [];
    public PresentationSettings Settings { get; set; } = new();
    public string? TemplateId { get; set; }

    public Slide? FindSlide(string id) => Slides.FirstOrDefault(s => s.Id == id);
    public MediaAsset? FindMedia(string? id) => id == null ? null : Media.FirstOrDefault(m => m.Id == id);
    public Fill BackgroundOf(Slide s) => s.Background ?? Theme.Background;
    /// <summary>Kullanılan medya kimlikleri (arka planlar ve dolgular dahil).</summary>
    public HashSet<string> UsedMedia()
    {
        var h = Slides.SelectMany(s => s.Elements.SelectMany(e => e.MediaIds())).ToHashSet();
        foreach (var s in Slides) if (s.Background?.MediaId is { } m) h.Add(m);
        if (Theme.Background.MediaId is { } t) h.Add(t);
        return h;
    }
    /// <summary>Slaytın bölümü: kendisinde veya öncesindeki en yakın bölüm başlangıcı.</summary>
    public string? SectionOf(int index)
    {
        for (int i = Math.Min(index, Slides.Count - 1); i >= 0; i--) if (Slides[i].SectionStart != null) return Slides[i].SectionStart;
        return null;
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        AllowOutOfOrderMetadataProperties = true,
        MaxDepth = 128
    };
    public static readonly JsonSerializerOptions Indented = new(Options) { WriteIndented = true };
    public static string To<T>(T o) => JsonSerializer.Serialize(o, Options);
    public static T From<T>(string s) => JsonSerializer.Deserialize<T>(s, Options) ?? throw new InvalidDataException("Boş içerik");
    public static T Clone<T>(T o) => From<T>(To(o));
}
