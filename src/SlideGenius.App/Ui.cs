using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;
using SlideGenius.Core.Model;
using SlideGenius.Rendering;
using Rect = Avalonia.Rect;

namespace SlideGenius.App;

/// <summary>Kısa arayüz kurucuları. Görünen her metin L.T üzerinden geçer.</summary>
public static class Ui
{
    public static T Dyn<T>(this T c, AvaloniaProperty p, string key) where T : Control { c[!p] = new DynamicResourceExtension(key); return c; }
    public static T Cls<T>(this T c, params string[] s) where T : StyledElement { foreach (var x in s) c.Classes.Add(x); return c; }
    public static T Tip<T>(this T c, string t) where T : Control { ToolTip.SetTip(c, L.T(t)); Avalonia.Automation.AutomationProperties.SetName(c, L.T(t)); return c; }
    public static T M<T>(this T c, double l, double t = 0, double r = 0, double b = 0) where T : Control { c.Margin = new(l, t, r, b); return c; }
    public static T At<T>(this T c, int row, int col, int cs = 1, int rs = 1) where T : Control { Grid.SetRow(c, row); Grid.SetColumn(c, col); Grid.SetColumnSpan(c, cs); Grid.SetRowSpan(c, rs); return c; }
    public static T Dock<T>(this T c, Dock d) where T : Control { DockPanel.SetDock(c, d); return c; }
    public static Control Icon(string n, double s = 18, string brush = "Fg") => new Viewbox { Width = s, Height = s, Child = new Canvas { Width = 24, Height = 24, Children = { new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(IconLibrary.PathData(n)), StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round }.Dyn(Shape.StrokeProperty, brush) } } };
    public static TextBlock Txt(string s, double size = 13, bool bold = false, bool dim = false, bool wrap = true) { var t = new TextBlock { Text = L.T(s), FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; if (dim) t.Classes.Add("dim"); return t; }
    public static Button Btn(string? icon, string? text, Action a, string cls = "t", string? tip = null) { var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 }; if (icon != null) sp.Children.Add(Icon(icon, 17, cls == "p" ? "White" : "Fg")); if (text != null) sp.Children.Add(new TextBlock { Text = L.T(text), VerticalAlignment = VerticalAlignment.Center }); var b = new Button { Content = sp }.Cls(cls); if (cls == "p" && icon != null) ((Avalonia.Controls.Shapes.Path)((Canvas)((Viewbox)sp.Children[0]).Child!).Children[0]).Stroke = Brushes.White; b.Click += (_, _) => Safe(a); if ((tip ?? text) is { } t) b.Tip(t); return b; }
    /// <summary>Üstte ikon, altta yazı olan araç düğmesi.</summary>
    public static Button Tool(string icon, string text, Action a, string? tip = null) { var b = new Button { Content = new StackPanel { Spacing = 3, Children = { Icon(icon, 20), new TextBlock { Text = L.T(text), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center } } }, MinWidth = 52, HorizontalContentAlignment = HorizontalAlignment.Center }.Cls("t"); b.Click += (_, _) => Safe(a); return b.Tip(tip ?? text); }
    public static Button Drop(string icon, string text, Func<Control> body, bool tool = true) { Button b = null!; b = tool ? Tool(icon, text, () => { }) : Btn(icon, text, () => { }); b.Click += (_, _) => Safe(() => { var f = new Flyout { Content = body(), Placement = PlacementMode.BottomEdgeAlignedLeft }; Current = f; f.ShowAt(b); }); return b; } public static FlyoutBase? Current; public static void CloseFlyout() { Current?.Hide(); Current = null; }
    public static StackPanel Col(double sp, params Control?[] c) { var s = new StackPanel { Spacing = sp }; foreach (var x in c) if (x != null) s.Children.Add(x); return s; } public static StackPanel Row(double sp, params Control?[] c) { var s = Col(sp, c); s.Orientation = Orientation.Horizontal; return s; }
    public static Control Sep() => new Border { Width = 1, Margin = new(6, 4) }.Dyn(Border.BackgroundProperty, "Line"); public static Control HSep() => new Border { Height = 1, Margin = new(0, 4) }.Dyn(Border.BackgroundProperty, "Line");
    public static Border Box(Control c, string bg = "Bg1", double pad = 14, double rad = 10, bool line = true) { var b = new Border { Child = c, Padding = new(pad), CornerRadius = new(rad), BorderThickness = new(line ? 1 : 0) }; b.Dyn(Border.BackgroundProperty, bg); b.Dyn(Border.BorderBrushProperty, "Line"); return b; }
    public static ComboBox Combo<T>(IEnumerable<(T V, string N)> items, T cur, Action<T> set, double w = double.NaN) { var l = items.ToList(); var c = new ComboBox { ItemsSource = l.Select(i => L.T(i.N)).ToList(), SelectedIndex = l.FindIndex(i => EqualityComparer<T>.Default.Equals(i.V, cur)), Width = w, HorizontalAlignment = double.IsNaN(w) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left }; c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0 && c.Tag as string != "sus") Safe(() => set(l[c.SelectedIndex].V)); }; return c; }
    public static CheckBox Check(string t, bool v, Action<bool> set) { var c = new CheckBox { Content = L.T(t), IsChecked = v }; c.IsCheckedChanged += (_, _) => { if (c.Tag as string != "sus") Safe(() => set(c.IsChecked == true)); }; return c; }
    public static TextBox Input(string v, string? hint = null, bool multi = false, double h = double.NaN) => new() { Text = v, Watermark = hint == null ? null : L.T(hint), AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = h };
    public static ScrollViewer Scroll(Control c) => new() { Content = c, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    /// <summary>Eylemi çalıştırır; hata olursa günlüğe yazar ve anlaşılır ileti gösterir.</summary>
    public static void Safe(Action a) { try { a(); } catch (Exception e) { Fail(e); } } public static async void Run(Func<Task> a) { try { await a(); } catch (OperationCanceledException) { } catch (Exception e) { Fail(e); } }
    public static Action<string, bool>? Toast; public static void Fail(Exception e) { AppServices.I.Log.Error("İşlem başarısız", e); Toast?.Invoke(e is SlideGenius.Ai.AiException or SlideGenius.Pptx.PptxImportException or SlideGenius.Infrastructure.ProjectException or NotSupportedException or InvalidDataException or InvalidOperationException or IOException ? L.T(e.Message) : L.T("Beklenmeyen bir hata oluştu. Ayrıntı günlük dosyasına yazıldı."), true); }
    public static void Info(string s) => Toast?.Invoke(L.T(s), false);

    // ---- pencereler ----
    public static Window Top => MainWindow.I!;
    public static async Task<T?> Dialog<T>(string title, double w, double h, Func<Action<T?>, Control> body, Window? owner = null) { var d = new Window { Title = "SlideGenius · " + L.T(title), Width = w, Height = h, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Icon = Top.Icon, MinWidth = Math.Min(w, 360), MinHeight = Math.Min(h, 200) }; if (double.IsNaN(h)) { d.Height = double.NaN; d.SizeToContent = SizeToContent.Height; d.CanResize = false; } T? res = default; d.Content = new Border { Padding = new(20), Child = body(r => { res = r; d.Close(); }) }; d.Focusable = true; d.Opened += (_, _) => { if (d.FocusManager?.GetFocusedElement() is not Control c || TopLevel.GetTopLevel(c) != d) d.Focus(); }; d.KeyDown += (_, e) => { if (e.Key == Key.Escape) d.Close(); }; await d.ShowDialog(owner ?? Top); return res; }
    public static Control Foot(params Control[] b) { var r = Row(8, b); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new(0, 16, 0, 0); return r; }
    public static Task<bool> Ask(string title, string msg, string yes = "Tamam", string no = "Vazgeç") => Dialog<bool>(title, 440, double.NaN, c => Col(0, Txt(title, 17, true), Txt(msg, 13).M(0, 8), Foot(Btn(null, no, () => c(false), "s"), Btn(null, yes, () => c(true), "p"))));
    public static Task<string?> Prompt(string title, string val, string? hint = null) { var t = Input(val, hint); t.AttachedToVisualTree += (_, _) => { t.Focus(); t.SelectAll(); }; return Dialog<string>(title, 420, double.NaN, c => { t.KeyDown += (_, e) => { if (e.Key == Key.Enter) c(t.Text ?? ""); }; return Col(10, Txt(title, 16, true), t, Foot(Btn(null, "Vazgeç", () => c(null), "s"), Btn(null, "Tamam", () => c(t.Text ?? ""), "p"))); }); }
    public static FilePickerFileType Ft(string n, params string[] e) => new(L.T(n)) { Patterns = e.Select(x => "*." + x).ToArray() };
    public static async Task<List<string>> Open(string title, bool multi, params FilePickerFileType[] t) { var r = await Top.StorageProvider.OpenFilePickerAsync(new() { Title = L.T(title), AllowMultiple = multi, FileTypeFilter = t }); return r.Select(f => f.TryGetLocalPath()).OfType<string>().ToList(); }
    public static async Task<string?> SaveAs(string title, string name, string ext, string tn) { var r = await Top.StorageProvider.SaveFilePickerAsync(new() { Title = L.T(title), SuggestedFileName = string.Concat(name.Split(System.IO.Path.GetInvalidFileNameChars())), DefaultExtension = ext, FileTypeChoices = [Ft(tn, ext)] }); var p = r?.TryGetLocalPath(); return p == null || p.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase) ? p : p + "." + ext; }
    public static async Task<string?> Folder(string title) { var r = await Top.StorageProvider.OpenFolderPickerAsync(new() { Title = L.T(title) }); return r.FirstOrDefault()?.TryGetLocalPath(); }
    /// <summary>İlerleme penceresiyle arka plan işi.</summary>
    public static async Task<T> Busy<T>(string title, Func<IProgress<double>, CancellationToken, T> work)
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6 }; var cts = new CancellationTokenSource(); var d = new Window { Title = "SlideGenius", Width = 380, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Icon = Top.Icon, Content = new Border { Padding = new(22), Child = Col(14, Txt(title, 15, true), bar, Foot(Btn(null, "İptal", cts.Cancel, "s"))) } }; bool done = false; d.Closing += (_, e) => { if (!done) { e.Cancel = true; cts.Cancel(); } }; var p = new Progress<double>(v => bar.Value = v); var sh = d.ShowDialog(Top); try { return await Task.Run(() => work(p, cts.Token)); } finally { done = true; d.Close(); await sh; }
    }

    // ---- renk seçici ----
    public static SKColor Sk(uint c) => new(c); public static Color Av(ColorRef r, Theme t) => Color.FromUInt32(r.Resolve(t));
    public static Button ColorBtn(Func<ColorRef?> get, Theme th, Action<ColorRef> set, bool allowNone = false, Action? none = null, double w = 44)
    {
        var sw = new Border { Width = w, Height = 20, CornerRadius = new(4), BorderThickness = new(1) }.Dyn(Border.BorderBrushProperty, "Line"); void Up() { var c = get(); sw.Background = c == null || c.Value.Alpha == 0 ? Brushes.Transparent : new SolidColorBrush(Av(c.Value, th)); } Up(); var b = new Button { Content = sw, Padding = new(3) }.Cls("t"); b.Tag = (Action)Up;
        b.Click += (_, _) =>
        {
            var f = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft }; void Pick(ColorRef c) { set(c with { Alpha = c.Alpha == 100 ? get()?.Alpha is > 0 and < 100 and var a ? a : 100 : c.Alpha }); Up(); } Button Sw(ColorRef c) { var q = new Button { Width = 22, Height = 22, Padding = new(0), Background = new SolidColorBrush(Av(c, th)), CornerRadius = new(4), BorderThickness = new(1) }.Dyn(TemplatedControl.BorderBrushProperty, "Line"); q.Click += (_, _) => { Safe(() => Pick(c)); }; ToolTip.SetTip(q, c.ToString()); return q; }
            var g = new UniformGrid { Columns = 10 }; string[] sl = ["bg", "text", "bg2", "text2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6"]; foreach (var t in new[] { 0, 60, 30, -25, -50 }) foreach (var s in sl) g.Children.Add(Sw(new(s, 0, t, 100)).M(1.5, 1.5, 1.5, 1.5)); var rec = Row(3); foreach (var r in AppServices.I.Set.RecentColors.Take(10)) if (ColorRef.TryParse(r, out var c)) rec.Children.Add(Sw(c));
            var hex = Input(get()?.ToString() ?? "", "#RRGGBB"); hex.Width = 110; void Hex() { if (ColorRef.TryParse(hex.Text, out var c)) { Rec(c); Safe(() => Pick(c)); } } hex.KeyDown += (_, e) => { if (e.Key == Key.Enter) Hex(); }; var al = new Slider { Minimum = 0, Maximum = 100, Value = get()?.Alpha ?? 100, Width = 130 }; al.ValueChanged += (_, _) => { if (get() is { } c) Safe(() => { set(c with { Alpha = (int)al.Value }); Up(); }); };
            var spec = new ColorView { IsAlphaVisible = false, IsAlphaEnabled = false, IsColorModelVisible = false, IsAccentColorsVisible = false, Width = 270, Height = 260, Color = get() is { } g0 ? Av(g0, th) : Colors.White }; spec.ColorChanged += (_, e) => { ColorRef c = new(null, e.NewColor.ToUInt32() & 0xFFFFFF, 0, 100); hex.Text = c.ToString(); Safe(() => Pick(c)); }; f.Closed += (_, _) => { if (get() is { IsTheme: false } c) Rec(c); };
            f.Content = Col(8, Txt("Tema renkleri", 12, true), g, rec.Children.Count > 0 ? rec : null, Row(6, hex, Btn("check", null, Hex, "s", "Uygula"), allowNone ? Btn("ban", "Yok", () => { none?.Invoke(); Up(); f.Hide(); }, "s") : null), Row(8, Txt("Opaklık", 12, dim: true), al), new Expander { Header = L.T("Özel renk"), Content = spec }); f.ShowAt(b);
        };
        return b; static void Rec(ColorRef c) { var l = AppServices.I.Set.RecentColors; l.Remove(c.ToString()); l.Insert(0, c.ToString()); if (l.Count > 10) l.RemoveRange(10, l.Count - 10); AppServices.I.Store.Save(); }
    }
}

/// <summary>SkiaSharp resmini (SKPicture) gösteren hafif denetim.</summary>
public class SkiaView : Control
{
    public SKPicture? Picture { get; private set; } public double DocW = 960, DocH = 540; public double Corner = 0; public void Show(SKPicture? p, double w, double h) { Picture = p; DocW = w; DocH = h; InvalidateMeasure(); InvalidateVisual(); }
    protected override Size MeasureOverride(Size a) { double w = double.IsInfinity(a.Width) ? 320 : a.Width, h = w * DocH / DocW; if (!double.IsInfinity(a.Height) && h > a.Height) { h = a.Height; w = h * DocW / DocH; } return new(w, h); }
    public override void Render(DrawingContext c) { if (Picture != null) c.Custom(new PicOp(new(Bounds.Size), Picture, (float)Math.Min(Bounds.Width / DocW, Bounds.Height / DocH), 0, 0, (float)Corner, false, (float)DocW, (float)DocH)); }
}
public sealed class PicOp(Rect b, SKPicture p, float scale, float x, float y, float corner = 0, bool shadow = false, float w = 0, float h = 0) : ICustomDrawOperation
{
    public Rect Bounds => b; public void Dispose() { } public bool HitTest(Point q) => b.Contains(q); public bool Equals(ICustomDrawOperation? o) => o is PicOp q && ReferenceEquals(q.P, P) && q.S == S && q.Bounds == b && q.X == X && q.Y == Y; SKPicture P => p; float S => scale; float X => x; float Y => y;
    public void Render(ImmediateDrawingContext ctx)
    {
        if (ctx.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature f) return; using var l = f.Lease(); var c = l.SkCanvas; c.Save(); if (shadow) { using var s = new SKPaint { Color = new(0, 0, 0, 90), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 12), IsAntialias = true }; c.DrawRect(x, y + 4, w * scale, h * scale, s); }
        if (corner > 0) { using var rr = new SKRoundRect(new((float)b.X, (float)b.Y, (float)b.Right, (float)b.Bottom), corner); c.ClipRoundRect(rr, SKClipOperation.Intersect, true); } c.Translate(x, y); c.Scale(scale); if (w > 0) c.ClipRect(new(0, 0, w, h)); c.DrawPicture(p); c.Restore();
    }
}
/// <summary>Görsel dosyası önizlemesi.</summary>
public static class Thumb
{
    public static Control File(string path, double h = 90) { try { using var s = System.IO.File.OpenRead(path); return new Image { Source = Avalonia.Media.Imaging.Bitmap.DecodeToHeight(s, (int)h * 2), Height = h, Stretch = Stretch.Uniform }; } catch { return Ui.Icon("image-off", 28, "Fg2"); } }
    public static Control Bytes(byte[]? b, double h) { try { if (b != null) return new Image { Source = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(b)), Stretch = Stretch.UniformToFill, Height = h }; } catch { } return new Border { Height = h, Child = Ui.Icon("presentation", 32, "Fg2") }.Dyn(Border.BackgroundProperty, "Bg3"); }
    /// <summary>Slaytı ölçeklenebilir önizleme olarak döndürür.</summary>
    public static SkiaView Slide(Presentation d, ImageCache img, Slide s, double corner = 0) { var v = new SkiaView { Corner = corner }; v.Show(new SlideRenderer(new RenderContext { Doc = d, Images = img }).Record(s), d.Width, d.Height); return v; }
}
