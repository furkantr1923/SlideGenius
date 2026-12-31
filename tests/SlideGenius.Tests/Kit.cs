using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using SkiaSharp;
using SlideGenius.App;
using SlideGenius.Core.Model;
using SlideGenius.Infrastructure;
using SlideGenius.Rendering;
using SlideGenius.Tests;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SlideGenius.Tests;

public static class TestApp
{
    public static readonly string Dir = Path.Combine(Path.GetTempPath(), "slidegenius-test-" + Environment.ProcessId);
    public static AppBuilder BuildAvaloniaApp() { Directory.CreateDirectory(Dir); Environment.SetEnvironmentVariable("SLIDEGENIUS_HOME", Path.Combine(Dir, "home")); _ = new AppServices(); return AppBuilder.Configure<App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }); }
}

/// <summary>Gerçek ana pencereyi başsız açar; fare ve klavye olayları gerçek denetimlere gider.</summary>
public abstract class UiTest : IDisposable
{
    protected MainWindow W { get; } protected EditorSession S => W.Session!; protected SlideCanvas C => EditorView.I!.C; protected static string Data(string f) => Path.Combine(AppContext.BaseDirectory, "Data", f); protected static string Tmp(string f) { var p = Path.Combine(TestApp.Dir, Guid.NewGuid().ToString("N")[..6] + "-" + f); return p; }
    protected UiTest() { AppServices.I.Set.Maximized = false; AppServices.I.Set.SnapToGuides = false; W = new MainWindow([]) { Width = 1440, Height = 880 }; W.Show(); Pump(); W.NewBlank(); Pump(); C.Fit(); Pump(); }
    public void Dispose() { S?.Discard(); W.Close(); Pump(); GC.SuppressFinalize(this); }
    protected static void Pump(int n = 3) { for (int i = 0; i < n; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } Dispatcher.UIThread.RunJobs(); }
    protected static void Wait(Func<bool> f, int ms = 15000) { var w = Stopwatch.StartNew(); while (!f()) { Assert.True(w.ElapsedMilliseconds < ms, "Süre doldu"); Pump(1); Thread.Sleep(10); } }
    protected Point At(double x, double y) => C.TranslatePoint(C.ToView(new(x, y)), W)!.Value;
    protected void Drag(double x1, double y1, double x2, double y2, RawInputModifiers m = 0) { W.MouseMove(At(x1, y1), m); W.MouseDown(At(x1, y1), MouseButton.Left, m); for (int i = 1; i <= 5; i++) W.MouseMove(At(x1 + (x2 - x1) * i / 5, y1 + (y2 - y1) * i / 5), m | RawInputModifiers.LeftMouseButton); W.MouseUp(At(x2, y2), MouseButton.Left, m); Pump(); }
    protected void Click(double x, double y, RawInputModifiers m = 0) { W.MouseMove(At(x, y), m); W.MouseDown(At(x, y), MouseButton.Left, m); W.MouseUp(At(x, y), MouseButton.Left, m); Pump(); }
    protected void Key(PhysicalKey k, RawInputModifiers m = 0) { W.KeyPressQwerty(k, m); W.KeyReleaseQwerty(k, m); Pump(); }
    protected static string Js(Presentation d) => System.Text.Json.JsonSerializer.Serialize(d, Core.Model.Json.Options);
    /// <summary>İki slaytın aynı pikselleri üretip üretmediğini ölçer (0 aynı, 255 ters).</summary>
    protected static double Diff(SKBitmap a, SKBitmap b) { using var c = b.Resize(a.Info, SKFilterQuality.High); var x = a.Pixels; var y = c.Pixels; double s = 0; for (int i = 0; i < x.Length; i++) s += Math.Abs(x[i].Red - y[i].Red) + Math.Abs(x[i].Green - y[i].Green) + Math.Abs(x[i].Blue - y[i].Blue); return s / x.Length / 3; }
    protected static SKBitmap Shot(Presentation d, ImageCache i, Slide s, int w = 640) { var h = (int)(w * d.Height / d.Width); var b = new SKBitmap(w, h); using var c = new SKCanvas(b); c.Scale((float)(w / d.Width)); using var p = new SlideRenderer(new RenderContext { Doc = d, Images = i }).Record(s); c.DrawPicture(p); return b; }
    protected static string? Office => (OperatingSystem.IsWindows() ? new[] { @"C:\Program Files\LibreOffice\program\soffice.exe" } : ["/usr/bin/soffice", "/usr/bin/libreoffice"]).FirstOrDefault(File.Exists);
    protected static string OfficePdf(string file) { var dir = Path.Combine(TestApp.Dir, "lo"); Directory.CreateDirectory(dir); using var p = Process.Start(new ProcessStartInfo(Office!, ["-env:UserInstallation=" + new Uri(Path.Combine(TestApp.Dir, "lopro")).AbsoluteUri, "--headless", "--convert-to", "pdf", "--outdir", dir, file]) { RedirectStandardOutput = true, RedirectStandardError = true })!; Assert.True(p.WaitForExit(120000)); return Path.Combine(dir, Path.GetFileNameWithoutExtension(file) + ".pdf"); }
}
