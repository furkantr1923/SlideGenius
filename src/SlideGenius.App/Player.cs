using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using SkiaSharp;
using SlideGenius.Core.Animation;
using SlideGenius.Core.Model;
using SlideGenius.Rendering;

namespace SlideGenius.App;

/// <summary>LibVLC ile ses/video. Video kareleri slayta çizilir, böylece döndürme ve animasyonla uyumlu kalır.</summary>
public sealed class MediaPlay : IDisposable
{
    static LibVLC? _vlc; static bool _tried; public static bool Available => Lib() != null; static LibVLC? Lib() { if (_tried) return _vlc; _tried = true; try { LibVLCSharp.Shared.Core.Initialize(); _vlc = new LibVLC("--no-osd", "--quiet", "--no-video-title-show"); } catch (Exception e) { AppServices.I.Log.Error("Medya motoru başlatılamadı", e); } return _vlc; }
    readonly MediaPlayer _p; readonly Media _m; IntPtr _buf; int _w, _h; SKImage? _img; readonly Lock _l = new(); public Action? Frame; public string ElementId { get; } readonly bool _loop; bool _dead; readonly MediaPlayer.LibVLCVideoLockCb? _lock; readonly MediaPlayer.LibVLCVideoDisplayCb? _disp; public bool Playing => !_dead && _p.IsPlaying; public long TimeMs => _dead ? 0 : _p.Time;
    MediaPlay(MediaElement e, string path, int w, int h) { ElementId = e.Id; _loop = e.Loop; _m = new Media(_vlc!, path, FromType.FromPath); _p = new MediaPlayer(_m) { Volume = e.Muted ? 0 : e.Volume, Mute = e.Muted }; if (e.IsVideo) { _w = Math.Clamp(w, 160, 1920) & ~1; _h = Math.Clamp(h, 90, 1080) & ~1; _buf = Marshal.AllocHGlobal(_w * _h * 4); _p.SetVideoFormat("RV32", (uint)_w, (uint)_h, (uint)_w * 4); _lock = (_, pl) => { Marshal.WriteIntPtr(pl, _buf); return IntPtr.Zero; }; _disp = (_, _) => { lock (_l) { if (_dead) return; _img = SKImage.FromPixelCopy(new SKImageInfo(_w, _h, SKColorType.Bgra8888, SKAlphaType.Opaque), _buf, _w * 4); } Frame?.Invoke(); }; _p.SetVideoCallbacks(_lock, null, _disp); } _p.EndReached += (_, _) => { if (_loop) ThreadPool.QueueUserWorkItem(_ => { if (!_dead) { _p.Stop(); _p.Play(); } }); }; }
    public static MediaPlay? Create(MediaElement e, string? path, double scale) => path == null || Lib() == null ? null : new(e, path, (int)(e.W * scale), (int)(e.H * scale)); public SKImage? Image { get { lock (_l) return _img; } }
    public void Play() => _p.Play(); public void Toggle() { if (_p.State == VLCState.Ended) { _p.Stop(); _p.Play(); } else if (_p.IsPlaying) _p.Pause(); else _p.Play(); } public void Pause(bool on) => _p.SetPause(on);
    public void Dispose() { _dead = true; ThreadPool.QueueUserWorkItem(_ => { try { _p.Stop(); _p.Dispose(); _m.Dispose(); if (_buf != IntPtr.Zero) Marshal.FreeHGlobal(_buf); } catch { } }); }
}

/// <summary>Sunum oynatma mantığı: slayt, animasyon adımı, geçiş, süre. Pencereden bağımsızdır.</summary>
public sealed class ShowState
{
    public Presentation Doc { get; } readonly List<Slide> _s; public ImageCache Images { get; } public int Index { get; private set; } public int Step { get; private set; } = -1; public AnimationTimeline Tl { get; private set; } = null!; readonly Stopwatch _step = new(), _trans = new(), _onSlide = new(); public Stopwatch Total { get; } = new(); public Slide? Prev { get; private set; } Dictionary<string, AnimState>? _prevSt; public bool Ended { get; private set; } public bool Paused { get; private set; } public Action? Moved; public Dictionary<string, List<List<SKPoint>>> Ink { get; } = []; public List<MediaPlay> Playing { get; } = []; readonly Func<MediaAsset, string?> _path; public double Scale = 1.5; public Action? Frame; public bool Sound = true;
    public ShowState(Presentation d, ImageCache img, string? startId, Func<MediaAsset, string?> path) { Doc = d; Images = img; _path = path; _s = d.Slides.Where(s => !s.Hidden || s.Id == startId).ToList(); if (_s.Count == 0) _s = d.Slides.ToList(); Index = Math.Max(0, _s.FindIndex(s => s.Id == startId)); Total.Start(); Enter(true, false); }
    public IReadOnlyList<Slide> Slides => _s; public Slide Current => _s[Index]; public Slide? Next => Index + 1 < _s.Count ? _s[Index + 1] : null; public bool InTransition => _trans.IsRunning && _trans.ElapsedMilliseconds < Current.Transition.DurationMs; public bool Animating => !Paused && (InTransition || (Step >= 0 && Step < Tl.Steps.Count && (_step.ElapsedMilliseconds < Tl.Steps[Step].DurationMs + 60 || Tl.Steps.Take(Step + 1).Any(s => s.Items.Any(i => i.Anim.Repeat == 0)))) || Playing.Any(p => p.Playing) || Current.Transition.AutoAfterMs != null);
    void Enter(bool fwd, bool trans) { foreach (var p in Playing) p.Dispose(); Playing.Clear(); Tl = new(Current, Doc.Width, Doc.Height); _onSlide.Restart(); _trans.Reset(); if (trans && Current.Transition.Kind != TransitionKind.None && Current.Transition.DurationMs > 0) _trans.Restart(); Step = fwd ? -1 : Tl.Steps.Count - 1; if (fwd && !trans | !_trans.IsRunning) AutoStart(); else if (!fwd) _step.Restart(); if (Sound) foreach (var m in Current.AllElements().OfType<MediaElement>().Where(m => m.Start == MediaStart.Auto)) Start(m); Moved?.Invoke(); }
    void AutoStart() { if (Tl.StartsAutomatically && Step < 0) { Step = 0; _step.Restart(); } } void Start(MediaElement m) { if (Playing.Any(p => p.ElementId == m.Id)) return; var a = Doc.FindMedia(m.MediaId); if (a == null) return; var p = MediaPlay.Create(m, _path(a), Scale); if (p == null) return; p.Frame = () => Frame?.Invoke(); Playing.Add(p); p.Play(); }
    public void ToggleMedia(string id) { var p = Playing.FirstOrDefault(p => p.ElementId == id); if (p != null) p.Toggle(); else if (Current.Find(id) is MediaElement m) Start(m); }
    /// <summary>Sonraki tıklama adımı ya da slayt.</summary>
    public void Forward() { if (Ended) return; if (InTransition) { _trans.Reset(); AutoStart(); return; } if (Step + 1 < Tl.Steps.Count) { Step++; _step.Restart(); Moved?.Invoke(); return; } if (Index + 1 < _s.Count) Go(Index + 1, true, true); else if (Doc.Settings.Loop) Go(0, true, true); else { Ended = true; foreach (var p in Playing) p.Pause(true); Moved?.Invoke(); } }
    public void Back() { if (Ended) { Ended = false; Moved?.Invoke(); return; } int min = Tl.StartsAutomatically ? 0 : -1; if (Step > min) { Step--; _step.Restart(); _done = true; Moved?.Invoke(); } else if (Index > 0) Go(Index - 1, false, false); } bool _done;
    public void Go(int i, bool fwd = true, bool trans = true) { Ended = false; i = Math.Clamp(i, 0, _s.Count - 1); _prevSt = States(); Prev = Current; Index = i; _done = !fwd; Enter(fwd, trans); if (fwd) _done = false; } public void TogglePause() { Paused = !Paused; if (Paused) { Total.Stop(); _step.Stop(); _trans.Stop(); _onSlide.Stop(); } else { Total.Start(); _step.Start(); _onSlide.Start(); if (_trans.ElapsedMilliseconds > 0) _trans.Start(); } foreach (var p in Playing) p.Pause(Paused); Moved?.Invoke(); }
    Dictionary<string, AnimState> States() => Tl.Evaluate(Step, _done ? 1e9 : _step.Elapsed.TotalMilliseconds);
    /// <summary>Zamanı ilerletir; otomatik geçişi başlatır.</summary>
    public void Tick() { if (Paused || Ended) return; if (_trans.IsRunning && !InTransition) { _trans.Reset(); AutoStart(); } if (Current.Transition.AutoAfterMs is { } a && !InTransition && _onSlide.ElapsedMilliseconds >= a + (Tl.Steps.Sum(s => s.DurationMs)) && Step >= Tl.Steps.Count - 1) Forward(); else if (Current.Transition.AutoAfterMs != null && !InTransition && Step < Tl.Steps.Count - 1 && _step.ElapsedMilliseconds >= (Step < 0 ? 0 : Tl.Steps[Step].DurationMs)) Forward(); }
    public void Draw(SKCanvas c)
    {
        if (Ended) { c.Clear(SKColors.Black); return; } var r = new SlideRenderer(new RenderContext { Doc = Doc, Images = Images, HideMediaIcons = false, LiveFrame = id => Playing.FirstOrDefault(p => p.ElementId == id)?.Image }); if (InTransition) TransitionRenderer.Draw(c, r, Doc, Prev, Current, _trans.Elapsed.TotalMilliseconds / Current.Transition.DurationMs, Tl.Evaluate(-1, 0), _prevSt); else r.DrawSlide(c, Current, States()); if (Ink.TryGetValue(Current.Id, out var ink)) { using var p = new SKPaint { Color = new(0xFFFF3B30), IsStroke = true, StrokeWidth = 3, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true }; foreach (var l in ink) { using var k = new SKPath(); k.MoveTo(l[0]); foreach (var q in l.Skip(1)) k.LineTo(q); c.DrawPath(k, p); } }
    }
    public SKPicture Record() { using var r = new SKPictureRecorder(); Draw(r.BeginRecording(new(0, 0, (float)Doc.Width, (float)Doc.Height))); return r.EndRecording(); } public void Close() { foreach (var p in Playing) p.Dispose(); Playing.Clear(); }
}

/// <summary>Tam ekran sunum penceresi; ikinci ekran varsa sunucu görünümünü de açar.</summary>
public sealed class PlayerWindow : Window
{
    readonly ShowState _st; readonly Surface _v; readonly DispatcherTimer _t; string _num = ""; bool _pen, _laser, _black; public PresenterWindow? PresenterView => _pres; PresenterWindow? _pres; readonly Border _bar, _hint; DateTime _move = DateTime.Now; volatile bool _dirty = true; readonly TextBlock _ht = new() { FontSize = 30, Foreground = Brushes.White }; public ShowState State => _st;
    public PlayerWindow(EditorSession s, bool fromStart, bool presenter)
    {
        Title = L.T("Sunum"); Background = Brushes.Black; Icon = Ui.Top.Icon; _st = new(Json.Clone(s.Doc), s.Images, fromStart ? null : s.CurrentId, a => s.Media.GetPath(a)); _v = new(this); _hint = new Border { Child = _ht, Background = new SolidColorBrush(Color.Parse("#B0000000")), CornerRadius = new(12), Padding = new(22, 12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, IsHitTestVisible = false };
        Button B(string i, string t, Action a) { var b = Ui.Btn(i, null, () => { a(); Focus(); }, "t", t); ((Avalonia.Controls.Shapes.Path)((Avalonia.Controls.Canvas)((Viewbox)((StackPanel)b.Content!).Children[0]).Child!).Children[0]).Stroke = Brushes.White; return b; }
        _bar = new Border { Background = new SolidColorBrush(Color.Parse("#C815161B")), CornerRadius = new(10), Padding = new(6), Margin = new(18), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0, Child = Ui.Row(2, B("chevron-first", "İlk slayt", () => _st.Go(0)), B("chevron-left", "Önceki", _st.Back), B("chevron-right", "Sonraki", _st.Forward), B("chevron-last", "Son slayt", () => _st.Go(_st.Slides.Count - 1)), B("pen", "Kalem", () => Mode(1)), B("pointer", "Lazer", () => Mode(2)), B("eraser", "Çizimleri sil", () => { _st.Ink.Clear(); _dirty = true; }), B("pause", "Duraklat / sürdür", _st.TogglePause), B("monitor-speaker", "Sunucu görünümü", () => TogglePresenter()), B("x", "Sunumdan çık", Close)) };
        Content = new Panel { Children = { _v, _bar, _hint } }; _st.Moved += () => { _dirty = true; if (_st.Ended) Hint(L.T("Sunum bitti. Çıkmak için tıkla veya Esc."), 0); else _hint.IsVisible = false; _pres?.Refresh(); }; _st.Frame = () => _dirty = true; _t = new(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => { _st.Tick(); if (_st.Animating || _dirty) { _dirty = false; _v.InvalidateVisual(); } if (_bar.Opacity > 0 && (DateTime.Now - _move).TotalSeconds > 2.5 && !_bar.IsPointerOver) { _bar.Opacity = 0; if (!_laser && !_pen) Cursor = new(StandardCursorType.None); } if (_hideAt is { } h && DateTime.Now > h) { _hint.IsVisible = false; _hideAt = null; } _pres?.Tick(); }); _t.Start();
        Opened += (_, _) => { var scr = Screens.All; var other = scr.FirstOrDefault(x => x != Screens.ScreenFromWindow(Ui.Top)); if (presenter && other != null) { Position = other.Bounds.Position; TogglePresenter(); } WindowState = WindowState.FullScreen; Activate(); Focus(); }; Closed += (_, _) => { _t.Stop(); _st.Close(); _pres?.Close(); }; Focusable = true; AddHandler(KeyDownEvent, Key, Avalonia.Interactivity.RoutingStrategies.Tunnel); PointerPressed += Down; PointerMoved += Move; PointerReleased += (_, _) => _line = null; PointerWheelChanged += (_, e) => { if (e.Delta.Y < 0) _st.Forward(); else _st.Back(); };
    }
    DateTime? _hideAt; void Hint(string s, double sec = 1.4) { _ht.Text = s; _hint.IsVisible = true; _hideAt = sec > 0 ? DateTime.Now.AddSeconds(sec) : null; } void Mode(int m) { _pen = m == 1 && !_pen; _laser = m == 2 && !_laser; Cursor = new(_laser ? StandardCursorType.None : _pen ? StandardCursorType.Cross : StandardCursorType.Arrow); _dirty = true; } public void TogglePresenter() { if (_pres != null) { _pres.Close(); _pres = null; return; } _pres = new(this); _pres.Closed += (_, _) => _pres = null; _pres.Show(); }
    List<SKPoint>? _line; Point _pt; SKPoint D(Point p) { double k = Math.Min(Bounds.Width / _st.Doc.Width, Bounds.Height / _st.Doc.Height); return new((float)((p.X - (Bounds.Width - _st.Doc.Width * k) / 2) / k), (float)((p.Y - (Bounds.Height - _st.Doc.Height * k) / 2) / k)); }
    void Down(object? s, PointerPressedEventArgs e) { if (_bar.IsPointerOver) return; Focus(); if (_st.Ended) { Close(); return; } if (_pen) { _line = [D(e.GetPosition(this))]; if (!_st.Ink.TryGetValue(_st.Current.Id, out var l)) _st.Ink[_st.Current.Id] = l = []; l.Add(_line); return; } if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed) { _st.Back(); return; } var p = D(e.GetPosition(this)); if (_st.Current.AllElements().OfType<MediaElement>().LastOrDefault(m => m.Bounds.Contains(new(p.X, p.Y))) is { } md) { _st.ToggleMedia(md.Id); _dirty = true; return; } if (_st.Current.Transition.OnClick || _st.Step + 1 < _st.Tl.Steps.Count) _st.Forward(); }
    void Move(object? s, PointerEventArgs e) { var p = e.GetPosition(this); if (Math.Abs(p.X - _pt.X) + Math.Abs(p.Y - _pt.Y) > 2) { _move = DateTime.Now; if (_bar.Opacity == 0) { _bar.Opacity = 1; if (!_laser && !_pen) Cursor = new(StandardCursorType.Arrow); } } _pt = p; if (_line != null) _line.Add(D(p)); if (_line != null || _laser) _dirty = true; }
    public void Key(object? s, KeyEventArgs e)
    {
        e.Handled = true; if (e.Key is >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9 or >= Avalonia.Input.Key.NumPad0 and <= Avalonia.Input.Key.NumPad9) { _num += (int)(e.Key >= Avalonia.Input.Key.NumPad0 && e.Key <= Avalonia.Input.Key.NumPad9 ? e.Key - Avalonia.Input.Key.NumPad0 : e.Key - Avalonia.Input.Key.D0); Hint(_num, 2.5); return; }
        switch (e.Key) { case Avalonia.Input.Key.Enter when _num.Length > 0: if (int.TryParse(_num, out var n)) { var t = _st.Doc.Slides.ElementAtOrDefault(n - 1); int i = t == null ? -1 : _st.Slides.ToList().FindIndex(x => x.Id == t.Id); if (i >= 0) _st.Go(i); else Hint(L.T("Böyle bir slayt yok")); } _num = ""; return; case Avalonia.Input.Key.Right or Avalonia.Input.Key.Down or Avalonia.Input.Key.Space or Avalonia.Input.Key.PageDown or Avalonia.Input.Key.Enter or Avalonia.Input.Key.N: if (_st.Ended) Close(); else _st.Forward(); break; case Avalonia.Input.Key.Left or Avalonia.Input.Key.Up or Avalonia.Input.Key.PageUp or Avalonia.Input.Key.Back: _st.Back(); break; case Avalonia.Input.Key.Home: _st.Go(0); break; case Avalonia.Input.Key.End: _st.Go(_st.Slides.Count - 1); break; case Avalonia.Input.Key.Escape: Close(); break; case Avalonia.Input.Key.P: Mode(1); break; case Avalonia.Input.Key.L: Mode(2); break; case Avalonia.Input.Key.E: _st.Ink.Clear(); _dirty = true; break; case Avalonia.Input.Key.B: _black = !_black; _dirty = true; break; case Avalonia.Input.Key.S: _st.TogglePause(); Hint(L.T(_st.Paused ? "Duraklatıldı" : "Sürüyor")); break; default: e.Handled = false; break; }
        _num = "";
    }
    sealed class Surface(PlayerWindow w) : Control
    {
        public override void Render(DrawingContext c)
        {
            var d = w._st.Doc; c.FillRectangle(Brushes.Black, new(Bounds.Size)); if (w._black) return; double k = Math.Min(Bounds.Width / d.Width, Bounds.Height / d.Height); w._st.Scale = k; c.Custom(new PicOp(new(Bounds.Size), w._st.Record(), (float)k, (float)((Bounds.Width - d.Width * k) / 2), (float)((Bounds.Height - d.Height * k) / 2), 0, false, (float)d.Width, (float)d.Height)); if (w._laser) { c.DrawEllipse(new SolidColorBrush(Color.Parse("#40FF2020")), null, w._pt, 15, 15); c.DrawEllipse(new SolidColorBrush(Color.Parse("#FFFF2020")), null, w._pt, 6, 6); }
        }
    }
}

/// <summary>Sunucu ekranı: geçerli ve sonraki slayt, notlar, geçen süre.</summary>
public sealed class PresenterWindow : Window
{
    readonly PlayerWindow _p; readonly SkiaView _cur = new(), _next = new(); readonly TextBlock _notes = Ui.Txt("", 20), _time = Ui.Txt("00:00", 34, true), _pos = Ui.Txt("", 16), _clock = Ui.Txt("", 16, dim: true); double _fs = 20;
    public PresenterWindow(PlayerWindow p)
    {
        _p = p; Title = L.T("Sunucu görünümü"); Icon = Ui.Top.Icon; Width = 1180; Height = 720; var g = new Grid { ColumnDefinitions = new("3*,2*"), RowDefinitions = new("Auto,*,Auto"), Margin = new(18) }; g.Children.Add(new DockPanel { Children = { Ui.Row(18, _time, _pos).Dock(Dock.Left), _clock.Dock(Dock.Right) }, LastChildFill = false }.At(0, 0, 2)); g.Children.Add(Ui.Box(_cur, "Bg0", 0).At(1, 0).M(0, 12, 14, 12)); g.Children.Add(new Grid { RowDefinitions = new("Auto,Auto,Auto,*"), Children = { Ui.Txt("Sonraki slayt", 13, true, true).At(0, 0), Ui.Box(_next, "Bg0", 0).At(1, 0).M(0, 6, 0, 14), Ui.Row(6, Ui.Txt("Konuşmacı notları", 13, true, true), Ui.Btn("a-arrow-down", null, () => _notes.FontSize = _fs = Math.Max(12, _fs - 2), tip: "Küçült"), Ui.Btn("a-arrow-up", null, () => _notes.FontSize = _fs = Math.Min(40, _fs + 2), tip: "Büyüt")).At(2, 0), Ui.Scroll(_notes).At(3, 0) } }.At(1, 1).M(0, 12, 0, 12));
        g.Children.Add(Ui.Row(8, Ui.Btn("chevron-left", "Önceki", p.State.Back, "s"), Ui.Btn("chevron-right", "Sonraki", p.State.Forward, "p"), Ui.Btn("pause", "Duraklat / sürdür", p.State.TogglePause, "s"), Ui.Btn("timer-reset", "Süreyi sıfırla", p.State.Total.Restart, "s"), Ui.Btn("x", "Sunumdan çık", p.Close, "s")).At(2, 0, 2)); Content = g; KeyDown += p.Key; Refresh();
    }
    public void Refresh() { var s = _p.State; _next.Show(s.Next == null ? null : new SlideRenderer(new RenderContext { Doc = s.Doc, Images = s.Images }).Record(s.Next), s.Doc.Width, s.Doc.Height); _notes.Text = s.Current.Notes.Length > 0 ? s.Current.Notes : L.T("Bu slaytta not yok."); _pos.Text = $"{L.T("Slayt")} {s.Index + 1} / {s.Slides.Count}"; } int _n;
    public void Tick() { var s = _p.State; if (_n++ % 4 == 0) { _cur.Show(s.Record(), s.Doc.Width, s.Doc.Height); _time.Text = s.Total.Elapsed.ToString(s.Total.Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss"); _clock.Text = DateTime.Now.ToString("HH:mm"); } }
}
