using System.Text.Json;
using SlideGenius.Ai;
using SlideGenius.Core.Model;
using SlideGenius.Design;
using SlideGenius.Infrastructure;
using SlideGenius.Rendering;

namespace SlideGenius.App;

/// <summary>Uygulama servisleri.</summary>
public sealed class AppServices
{
    public static AppServices I { get; private set; } = null!;
    public AppPaths Paths { get; } public Log Log { get; } public SettingsStore Store { get; } public AppSettings Set => Store.Value; public SecretStore Secrets { get; } public ProjectService Projects { get; } public SpellService Spell { get; } public HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(120) }; public AssistantService Ai { get; }
    public static string Res(string sub) => Path.Combine(AppContext.BaseDirectory, "resources", sub);
    public AppServices(string? root = null)
    {
        I = this; Paths = new(root); Log = new(Paths); Store = new(Paths, Log); Secrets = new(Paths); Projects = new(Paths, Log); Spell = new(Res("dictionaries")); foreach (var w in Set.CustomWords) Spell.Custom.Add(w); Ai = new(Store, Secrets, Http); FontService.Default.LoadFolder(Res("fonts")); SlideGenius.Pptx.PptxImporter.MetafileConverter = SystemTools.MetafileToPng; L.Load(Set.Language);
    }
    public static string? Gallery(MediaStore m, string name) { var f = Path.Combine(Res("gallery"), name + ".jpg"); return File.Exists(f) ? m.AddFile(f).Id : null; }
    public (Presentation, MediaStore) FromTemplate(Template t) { MediaStore? ms = null; var p = TemplateCatalog.Create(t, (d, n) => Gallery(ms ??= new(Paths, d), n)); p.Author = Set.Author; ms ??= new(Paths, p); var r = new SlideRenderer(new RenderContext { Doc = p, Images = new(ms) }); foreach (var s in p.Slides) ElementOps.UpdateConnectors(s, r); return (p, ms); }
    public (Presentation, MediaStore) FromOutline(Outline o, string theme) { MediaStore? ms = null; var p = OutlineBuilder.Build(o, theme, (d, n) => Gallery(ms ??= new(Paths, d), n)); p.Author = Set.Author; ms ??= new(Paths, p); return (p, ms); }
    // kullanıcı şablonları .sgx olarak durur
    public List<(string Path, string Name)> UserTemplates() => Directory.GetFiles(Paths.UserTemplates, "*.sgx").Select(f => (f, Path.GetFileNameWithoutExtension(f))).ToList();
}

/// <summary>Arayüz dili. Anahtar Türkçe metnin kendisidir; İngilizce karşılıklar resources/lang/en.json içindedir.</summary>
public static class L
{
    static Dictionary<string, string> _d = []; public static string Lang { get; private set; } = "tr"; public static HashSet<string> Seen { get; } = [];
    public static void Load(string lang) { Lang = lang; _d = []; var f = Path.Combine(AppServices.Res("lang"), lang + ".json"); if (lang != "tr" && File.Exists(f)) _d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f)) ?? []; }
    public static string T(string s) { Seen.Add(s); return _d.TryGetValue(s, out var v) ? v : s; }
}
