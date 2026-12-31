using System.Text.Json;
using SlideGenius.Core.Model;

namespace SlideGenius.Infrastructure;

/// <summary>Uygulama verilerinin klasörleri. Testler SLIDEGENIUS_HOME ile ayrı klasör kullanır.</summary>
public sealed class AppPaths
{
    public string Root { get; }
    public AppPaths(string? root = null)
    {
        Root = root ?? Environment.GetEnvironmentVariable("SLIDEGENIUS_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlideGenius");
        foreach (var d in new[] { Root, Workspace, Recovery, Versions, Backups, Logs, UserTemplates, Library, Thumbs }) Directory.CreateDirectory(d);
    }
    public string Workspace => Path.Combine(Root, "calisma");
    public string Recovery => Path.Combine(Root, "kurtarma");
    public string Versions => Path.Combine(Root, "surumler");
    public string Backups => Path.Combine(Root, "yedekler");
    public string Logs => Path.Combine(Root, "gunluk");
    public string UserTemplates => Path.Combine(Root, "sablonlar");
    public string Library => Path.Combine(Root, "galeri");
    public string Thumbs => Path.Combine(Root, "onizleme");
    public string Settings => Path.Combine(Root, "ayarlar.json");
    public string Secrets => Path.Combine(Root, "anahtarlar.dat");
}

/// <summary>Atomik yazma: önce geçici dosya, sonra yer değiştirme.</summary>
public static class SafeFile
{
    public static void WriteAllBytes(string path, byte[] data)
    {
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp"; try { using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write)) { f.Write(data); f.Flush(true); } File.Move(tmp, path, true); } finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public static void WriteAllText(string path, string s) => WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(s));
}

/// <summary>Günlük dosyası. Belge içeriği ve anahtarlar yazılmaz; kullanıcı klasörü maskelenir.</summary>
public sealed class Log(AppPaths p)
{
    readonly Lock _l = new(); static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public string FilePath => Path.Combine(p.Logs, $"slidegenius-{DateTime.Now:yyyyMMdd}.log");
    public void Info(string m) => W("BİLGİ", m); public void Error(string m, Exception? e = null) => W("HATA", e == null ? m : $"{m}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
    void W(string lv, string m) { try { m = Mask(m); lock (_l) { File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss.fff} {lv} {m}\n"); foreach (var f in Directory.GetFiles(p.Logs, "*.log").Where(f => File.GetLastWriteTime(f) < DateTime.Now.AddDays(-14))) File.Delete(f); } } catch { } }
    public static string Mask(string m)
    {
        if (Home.Length > 3) m = m.Replace(Home, "~", StringComparison.OrdinalIgnoreCase); return System.Text.RegularExpressions.Regex.Replace(m, @"(sk-|gsk_|AIza|Bearer\s+|key=)[A-Za-z0-9_\-\.]{8,}", "$1***");
    }
}

public sealed class RecentItem { public string Path { get; set; } = ""; public string Title { get; set; } = ""; public DateTime Opened { get; set; } public bool Favorite { get; set; } public int Slides { get; set; } }
public sealed class BrandKit
{
    public string Id { get; set; } = SlideElement.NewId(); public string Name { get; set; } = "Markam"; public string? LogoPath { get; set; } public string[] Colors { get; set; } = ["#3D5AFE", "#00B8A9", "#FFB400", "#F6416C", "#7C4DFF", "#26A7DE"]; public string Bg { get; set; } = "#FFFFFF"; public string Text { get; set; } = "#1B1F2A";
    public string HeadingFont { get; set; } = "Poppins"; public string BodyFont { get; set; } = "Inter"; public string LogoPosition { get; set; } = "sag-ust"; public double LogoSize { get; set; } = 60; public string Footer { get; set; } = ""; public bool SlideNumbers { get; set; } = true; public bool SkipLogoOnCover { get; set; }
    public Theme ToTheme(Theme baseTheme) { var t = baseTheme.Clone(); t.Id = "marka-" + Id; t.Name = Name; t.Bg = Bg; t.Text = Text; t.Accents = Colors.Concat(t.Accents).Take(6).ToArray(); t.Link = Colors[0]; t.HeadingFont = HeadingFont; t.BodyFont = BodyFont; bool dk = ColorMath.Luminance(t.GetSlot("bg")) < .2; t.Bg2 = Mix(dk ? .10 : .05); t.Text2 = Mix(dk ? .68 : .65); return t; string Mix(double a) => "#" + ColorMath.Blend(t.GetSlot("text"), t.GetSlot("bg"), a).ToString("X6"); }
}
public sealed class AppSettings
{
    public string ThemeMode { get; set; } = "dark"; public string Language { get; set; } = "tr"; public int AutoSaveSeconds { get; set; } = 60; public bool AutoSaveToFile { get; set; } = true; public string Author { get; set; } = Environment.UserName; public bool SnapToGuides { get; set; } = true; public bool ShowGrid { get; set; } public bool SpellCheck { get; set; } = true; public string SpellLanguage { get; set; } = "tr";
    public List<RecentItem> Recent { get; set; } = []; public List<string> FavoriteTemplates { get; set; } = []; public List<string> RecentTemplates { get; set; } = []; public List<BrandKit> Brands { get; set; } = []; public List<Theme> CustomThemes { get; set; } = []; public List<string> CustomWords { get; set; } = [];
    public string AiProvider { get; set; } = ""; public string AiModel { get; set; } = ""; public string AiEndpoint { get; set; } = ""; public List<string> RecentColors { get; set; } = []; public double WindowW { get; set; } = 1440; public double WindowH { get; set; } = 880; public bool Maximized { get; set; } = true; public bool EmbedLinkedMedia { get; set; } = true;
}
public sealed class SettingsStore
{
    readonly AppPaths _p; readonly Log _log; public AppSettings Value { get; private set; }
    public SettingsStore(AppPaths p, Log log) { _p = p; _log = log; Value = Load(); }
    AppSettings Load() { foreach (var f in new[] { _p.Settings, _p.Settings + ".bak" }) try { if (File.Exists(f)) return Json.From<AppSettings>(File.ReadAllText(f)); } catch (Exception e) { _log.Error("Ayarlar okunamadı, yedek deneniyor", e); } return new(); }
    public void Save() { try { if (File.Exists(_p.Settings)) File.Copy(_p.Settings, _p.Settings + ".bak", true); SafeFile.WriteAllText(_p.Settings, JsonSerializer.Serialize(Value, Json.Indented)); } catch (Exception e) { _log.Error("Ayarlar yazılamadı", e); } }
    public void Touch(string path, string title, int slides) { var l = Value.Recent; var o = l.FirstOrDefault(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)); if (o != null) l.Remove(o); l.Insert(0, new() { Path = path, Title = title, Opened = DateTime.Now, Favorite = o?.Favorite ?? false, Slides = slides }); while (l.Count > 60) { int i = l.FindLastIndex(r => !r.Favorite); if (i < 0) break; l.RemoveAt(i); } Save(); }
}
/// <summary>API anahtarları Windows'ta DPAPI ile, kullanıcı hesabına bağlı şifrelenir.</summary>
public sealed class SecretStore(AppPaths p)
{
    Dictionary<string, string> Load() { try { if (!File.Exists(p.Secrets)) return []; var b = File.ReadAllBytes(p.Secrets); if (OperatingSystem.IsWindows()) b = System.Security.Cryptography.ProtectedData.Unprotect(b, "SlideGenius"u8.ToArray(), System.Security.Cryptography.DataProtectionScope.CurrentUser); return JsonSerializer.Deserialize<Dictionary<string, string>>(b) ?? []; } catch { return []; } }
    public string? Get(string k) => Load().GetValueOrDefault(k);
    public void Set(string k, string? v)
    {
        var d = Load(); if (string.IsNullOrWhiteSpace(v)) d.Remove(k); else d[k] = v.Trim(); var b = JsonSerializer.SerializeToUtf8Bytes(d); if (OperatingSystem.IsWindows()) b = System.Security.Cryptography.ProtectedData.Protect(b, "SlideGenius"u8.ToArray(), System.Security.Cryptography.DataProtectionScope.CurrentUser); SafeFile.WriteAllBytes(p.Secrets, b); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(p.Secrets, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
