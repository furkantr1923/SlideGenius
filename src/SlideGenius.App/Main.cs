using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using SlideGenius.Core.Model;
using SlideGenius.Design;
using SlideGenius.Infrastructure;

namespace SlideGenius.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this); public static void ApplyTheme() { if (Current != null) Current.RequestedThemeVariant = AppServices.I.Set.ThemeMode == "light" ? ThemeVariant.Light : ThemeVariant.Dark; }
    public override void OnFrameworkInitializationCompleted() { Resources["UiFont"] = OperatingSystem.IsWindows() && SlideGenius.Rendering.FontService.Default.IsInstalled("Segoe UI") ? new FontFamily("Segoe UI") : new FontFamily(new Uri("file://" + AppServices.Res("fonts") + "/"), "#Inter"); ApplyTheme(); if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.MainWindow = new MainWindow(d.Args ?? []); base.OnFrameworkInitializationCompleted(); }
}
public static class Program
{
    [STAThread] public static int Main(string[] args)
    {
        var s = new AppServices(); AppDomain.CurrentDomain.UnhandledException += (_, e) => s.Log.Error("Beklenmeyen hata", e.ExceptionObject as Exception); TaskScheduler.UnobservedTaskException += (_, e) => { s.Log.Error("Arka plan hatası", e.Exception); e.SetObserved(); }; s.Log.Info($"SlideGenius {typeof(Program).Assembly.GetName().Version} başladı · {Environment.OSVersion}"); try { return Build().StartWithClassicDesktopLifetime(args); } catch (Exception e) { s.Log.Error("Uygulama kapandı", e); MainWindow.I?.Session?.RecoverTickAsync().Wait(3000); return 1; }
    }
    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect().With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software] });
}

/// <summary>Ana pencere: sol gezinme, sayfalar, dosya işlemleri, otomatik kaydetme.</summary>
public sealed class MainWindow : Window
{
    public static MainWindow? I { get; private set; } AppServices S => AppServices.I; public EditorSession? Session { get; private set; } EditorView? _ed; readonly ContentControl _page = new(); readonly StackPanel _nav = new() { Spacing = 4, Margin = new(8, 10) }; public string PageId { get; private set; } = "ev"; readonly StackPanel _toast = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 60), Spacing = 6, IsHitTestVisible = false }; readonly DispatcherTimer _rec, _auto; bool _force; DateTime _lastAuto = DateTime.Now; bool _saving; readonly string[] _args;
    public MainWindow(string[] args)
    {
        I = this; _args = args; Title = "SlideGenius"; Icon = new(AssetLoader.Open(new Uri("avares://SlideGenius/Assets/slidegenius.ico"))); MinWidth = 1080; MinHeight = 640; Width = S.Set.WindowW; Height = S.Set.WindowH; if (S.Set.Maximized) WindowState = WindowState.Maximized; Ui.Toast = Toast; Content = new Panel { Children = { new DockPanel { Children = { new Border { Child = _nav, Width = 92, BorderThickness = new(0, 0, 1, 0) }.Dyn(Border.BackgroundProperty, "Bg1").Dyn(Border.BorderBrushProperty, "Line").Dock(Dock.Left), _page } }, _toast } }; Go("ev");
        _rec = new(TimeSpan.FromSeconds(4), DispatcherPriority.Background, (_, _) => Ui.Run(async () => { if (Session != null) await Session.RecoverTickAsync(); })); _rec.Start(); _auto = new(TimeSpan.FromSeconds(5), DispatcherPriority.Background, (_, _) => Ui.Run(AutoSave)); _auto.Start(); Opened += (_, _) => Ui.Run(Start); Closing += OnClose; KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.O && e.KeyModifiers == Avalonia.Input.KeyModifiers.Control) OpenFile(); else if (e.Key == Avalonia.Input.Key.N && e.KeyModifiers == Avalonia.Input.KeyModifiers.Control) NewBlank(); };
    }
    async Task Start() { _ = Task.Run(() => { S.Projects.CleanWorkspace(); try { S.Spell.Warm(S.Set.SpellLanguage); } catch (Exception e) { S.Log.Error("Sözlük yüklenemedi", e); } }); foreach (var r in S.Projects.FindRecoveries()) { if (await Ui.Ask("Kurtarılan çalışma", $"\"{r.Title}\" {L.T("sunumunda kaydedilmemiş değişiklikler bulundu.")} ({r.Time:dd.MM.yyyy HH:mm}, {r.Slides} {L.T("slayt")})", "Kurtar", "Sil")) { var o = S.Projects.OpenRecovery(r); OpenDoc(o.Doc, o.Media, r.OriginalPath, true); break; } File.Delete(r.File); } if (_args.FirstOrDefault(File.Exists) is { } f) OpenPath(f); }
    async Task AutoSave() { if (_saving || Session is not { Dirty: true, Path: not null } s || !S.Set.AutoSaveToFile || (DateTime.Now - _lastAuto).TotalSeconds < S.Set.AutoSaveSeconds) return; _saving = true; _lastAuto = DateTime.Now; try { await s.SaveAsync(s.Path, false); _ed?.C.InvalidateVisual(); UpdateTitle(); } finally { _saving = false; } }
    public void Toast(string m, bool err) { var b = Ui.Box(new DockPanel { Children = { Ui.Icon(err ? "circle-alert" : "circle-check", 17, "Acc").Dock(Dock.Left).M(0, 0, 10), new TextBlock { Text = m, MaxWidth = 560, TextWrapping = TextWrapping.Wrap } } }, "Bg3", 12); _toast.Children.Add(b); DispatcherTimer.RunOnce(() => _toast.Children.Remove(b), TimeSpan.FromSeconds(err ? 6 : 3)); while (_toast.Children.Count > 3) _toast.Children.RemoveAt(0); }
    public void Rebuild() { if (Session != null) _ed = new(Session); Go(PageId); }
    public void Go(string id)
    {
        if (id == "editor" && Session == null) id = "ev"; PageId = id; _nav.Children.Clear(); _nav.Children.Add(new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://SlideGenius/Assets/logo.png"))), Width = 38, Margin = new(0, 2, 0, 12) }); foreach (var (k, i, n) in new[] { ("ev", "house", "Ana sayfa"), ("editor", "pen-tool", "Editör"), ("sablon", "layout-template", "Şablonlar"), ("marka", "palette", "Tema"), ("ai", "sparkles", "Yapay zekâ"), ("ayar", "settings", "Ayarlar") }) { var b = Ui.Tool(i, n, () => Go(k)); b.IsEnabled = k != "editor" || Session != null; if (k == id) b.Classes.Add("on"); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Padding = new(2, 7); _nav.Children.Add(b); }
        _page.Content = id switch { "editor" => _ed, "sablon" => Pages.Templates(), "marka" => Pages.Brand(), "ai" => Pages.AiPage(), "ayar" => Pages.Settings(), _ => Pages.Home() }; UpdateTitle();
    }
    public void UpdateTitle() => Title = Session == null ? "SlideGenius" : $"{(Session.Dirty ? "● " : "")}{Session.Doc.Title} · SlideGenius";
    // ---- dosya ----
    async Task<bool> Leave() { if (Session is not { Dirty: true } s) return true; int r = await Ui.Dialog<int>("Kaydedilsin mi?", 460, double.NaN, c => Ui.Col(6, Ui.Txt("Değişiklikler kaydedilsin mi?", 17, true), new TextBlock { Text = s.Doc.Title }, Ui.Foot(Ui.Btn(null, "Vazgeç", () => c(0), "s"), Ui.Btn(null, "Kaydetme", () => c(1), "s"), Ui.Btn("save", "Kaydet", () => c(2), "p")))); if (r == 2) return await SaveCore(false); if (r == 1) s.Discard(); return r > 0; }
    public void OpenDoc(Presentation d, MediaStore? m, string? path, bool dirty) { Session = new(d, m ?? new MediaStore(S.Paths, d), path); if (dirty) Session.MarkDirty(); _ed = new(Session); Go("editor"); }
    void Guard(Action a) => Ui.Run(async () => { if (await Leave()) a(); }); public void NewBlank() => Guard(() => { var d = new Presentation { Author = S.Set.Author, Theme = ThemeCatalog.Get("safir") }; d.Slides.Add(LayoutCatalog.Create("baslik", d)); OpenDoc(d, null, null, false); }); public void UseTemplate(Template t) => Guard(() => { var (d, m) = S.FromTemplate(t); S.Set.RecentTemplates.Remove(t.Id); S.Set.RecentTemplates.Insert(0, t.Id); if (S.Set.RecentTemplates.Count > 8) S.Set.RecentTemplates.RemoveAt(8); S.Store.Save(); OpenDoc(d, m, null, false); });
    public void OpenCopy(Presentation d, string title) => Guard(() => { var old = new MediaStore(S.Paths, d); var n = Json.Clone(d); n.Id = Guid.NewGuid().ToString("N"); n.Title = title; n.Media.Clear(); var ms = new MediaStore(S.Paths, n); foreach (var a in d.Media) if (old.GetPath(a) is { } p) { File.Copy(p, ms.StorePath(a), true); n.Media.Add(Json.Clone(a)); } OpenDoc(n, ms, null, false); });
    public void OpenFile() => Ui.Run(async () => { var f = await Ui.Open("Sunum aç", false, Ui.Ft("Sunumlar", "sgx", "pptx", "ppt"), Ui.Ft("SlideGenius projesi", "sgx")); if (f.Count > 0) OpenPath(f[0]); }); public void ImportPptx() => Ui.Run(async () => { var f = await Ui.Open("PowerPoint dosyası seç", false, Ui.Ft("PowerPoint", "pptx", "ppt")); if (f.Count > 0) OpenPath(f[0]); });
    public void OpenPath(string path) => Guard(() =>
    {
        if (!path.EndsWith(".sgx", StringComparison.OrdinalIgnoreCase)) { Dialogs.Compat(path, (d, m) => OpenDoc(d, m, null, true)); return; } if (!File.Exists(path)) { Toast(L.T("Dosya bulunamadı. Taşınmış veya silinmiş olabilir."), true); return; }
        Ui.Run(async () => { try { var o = await Ui.Busy("Proje açılıyor", (_, _) => S.Projects.Open(path)); OpenDoc(o.Doc, o.Media, path, false); S.Store.Touch(path, o.Doc.Title, o.Doc.Slides.Count); if (o.Warnings.Count > 0) await Dialogs.Report("Proje açıldı", "Bazı öğeler dikkat istiyor.", o.Warnings.Select(w => (1, w)), "Tamam", false); } catch (ProjectException e) { var t = S.Set.Recent.FirstOrDefault(r => r.Path == path)?.Title ?? Path.GetFileNameWithoutExtension(path); if (S.Projects.FindBackup(t) is { } b && await Ui.Ask("Proje açılamadı", e.Message + "\n\n" + L.T("Son kaydetmeden önceki yedek bulundu. Yedek açılsın mı?"), "Yedeği aç")) { var o = S.Projects.Open(b); OpenDoc(o.Doc, o.Media, null, true); } else Ui.Fail(e); } });
    });
    async Task<bool> SaveCore(bool ask) { if (Session is not { } s) return false; _ed?.C.EndEdit(); var p = s.Path; if (p == null || ask) { p = await Ui.SaveAs("Projeyi kaydet", s.Doc.Title, "sgx", "SlideGenius projesi"); if (p == null) return false; if (s.Doc.Title is "Adsız sunum" or "" || s.Doc.TemplateId != null && s.Path == null) s.Doc.Title = Path.GetFileNameWithoutExtension(p); } while (_saving) await Task.Delay(50); _saving = true; try { await s.SaveAsync(p); } finally { _saving = false; _lastAuto = DateTime.Now; } Toast(L.T("Kaydedildi"), false); _ed?.C.Redraw(); UpdateTitle(); return true; } public void Save() => Ui.Run(() => SaveCore(false)); public void SaveAs() => Ui.Run(() => SaveCore(true));
    void OnClose(object? _, WindowClosingEventArgs e) { S.Set.Maximized = WindowState == WindowState.Maximized; if (!S.Set.Maximized) { S.Set.WindowW = Width; S.Set.WindowH = Height; } S.Store.Save(); if (_force || Session is not { Dirty: true }) return; e.Cancel = true; Ui.Run(async () => { if (await Leave()) { _force = true; Close(); } }); }
}
