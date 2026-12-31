using SkiaSharp;
using SlideGenius.Core.History;
using SlideGenius.Core.Model;
using SlideGenius.Design;
using SlideGenius.Infrastructure;
using SlideGenius.Rendering;

namespace SlideGenius.App;

/// <summary>Açık sunum: seçim, düzenleme komutları, geri alma, kaydetme. Pencereden bağımsız test edilir.</summary>
public sealed class EditorSession
{
    readonly AppServices S = AppServices.I; public Presentation Doc { get; } public MediaStore Media { get; } public ImageCache Images { get; } public DocumentHistory H { get; } public string? Path { get; set; } public string CurrentId { get; private set; } public List<string> SlideSel { get; } = []; public List<string> Sel { get; } = [];
    public event Action<DocumentChange>? Changed; public event Action? SelectionChanged; public event Action? SlideChanged; long _saved, _rec; public bool Dirty => H.Revision != _saved; static string? _clip; static string? _clipDoc;
    public EditorSession(Presentation d, MediaStore m, string? path) { Doc = d; Media = m; Images = new(m); Path = path; H = new(d); CurrentId = d.Slides[0].Id; SlideSel.Add(CurrentId); H.Changed += c => { Fix(); Changed?.Invoke(c); }; }
    public RenderContext Ctx(bool editor = false) => new() { Doc = Doc, Images = Images, Editor = editor }; public SlideRenderer R => new(Ctx()); public DesignAssistant Assistant => new(Ctx());
    public Slide Current => Doc.FindSlide(CurrentId) ?? Doc.Slides[0]; public int Index => Math.Max(0, Doc.Slides.FindIndex(s => s.Id == CurrentId)); public IEnumerable<SlideElement> Selected => Sel.Select(i => Current.Find(i)).OfType<SlideElement>(); public SlideElement? Single => Sel.Count == 1 ? Current.Find(Sel[0]) : null;
    void Fix() { if (Doc.FindSlide(CurrentId) == null) { CurrentId = Doc.Slides[Math.Clamp(_lastIndex, 0, Doc.Slides.Count - 1)].Id; SlideSel.Clear(); SlideSel.Add(CurrentId); Sel.Clear(); SlideChanged?.Invoke(); } SlideSel.RemoveAll(i => Doc.FindSlide(i) == null); if (Sel.RemoveAll(i => Current.Find(i) == null) > 0) SelectionChanged?.Invoke(); _lastIndex = Index; } int _lastIndex;
    public void GoTo(string id, bool keepSel = false) { if (Doc.FindSlide(id) == null) return; bool ch = id != CurrentId; CurrentId = id; _lastIndex = Index; if (!keepSel) { SlideSel.Clear(); SlideSel.Add(id); } if (ch) { Sel.Clear(); SlideChanged?.Invoke(); } SelectionChanged?.Invoke(); }
    public void Select(params string[] ids) { Sel.Clear(); Sel.AddRange(ids.Distinct()); SelectionChanged?.Invoke(); } public void Toggle(string id) { if (!Sel.Remove(id)) Sel.Add(id); SelectionChanged?.Invoke(); }
    public void SelectAll() => Select(Current.Elements.Where(e => !e.Locked && !e.Hidden).Select(e => e.Id).ToArray());

    /// <summary>Geçerli slaytı değiştirir; bağlantılar ve grup kutuları güncellenir.</summary>
    public void Edit(string label, Action a, string? key = null) => H.Edit(L.T(label), () => { a(); Settle(); }, [CurrentId], key);
    public void Settle() { foreach (var g in Current.AllElements().OfType<GroupElement>()) if (g.Rotation == 0) g.FitToChildren(); ElementOps.UpdateConnectors(Current, R); }
    public void EditSel(string label, Action<SlideElement> f, string? key = null) { var l = Selected.ToList(); if (l.Count > 0) Edit(label, () => { foreach (var e in l) f(e); }, key == null ? null : key + string.Join(',', Sel)); }
    public void EditDoc(string label, Action a, IEnumerable<string>? slides = null, string? key = null) => H.Edit(L.T(label), a, slides ?? [], key);

    // ---- slayt ----
    public Slide AddSlide(string layout = "icerik") { var s = LayoutCatalog.Create(layout, Doc); s.Transition.Kind = Current.Transition.Kind == TransitionKind.Morph ? TransitionKind.Fade : Current.Transition.Kind; InsertSlides([s], "Slayt ekle"); return s; }
    public void InsertSlides(List<Slide> l, string label) { int i = Index + 1; EditDoc(label, () => Doc.Slides.InsertRange(Math.Min(i, Doc.Slides.Count), l)); GoTo(l[0].Id); }
    public List<string> SlideTargets => SlideSel.Count > 0 ? SlideSel.OrderBy(i => Doc.Slides.FindIndex(s => s.Id == i)).ToList() : [CurrentId];
    public void DuplicateSlides() { var t = SlideTargets; var cl = t.Select(i => Doc.FindSlide(i)!.Clone(true)).ToList(); foreach (var c in cl) c.SectionStart = null; int at = Doc.Slides.FindIndex(s => s.Id == t[^1]) + 1; EditDoc("Slaytı çoğalt", () => { Doc.Slides.InsertRange(at, cl); }); GoTo(cl[0].Id); SlideSel.Clear(); SlideSel.AddRange(cl.Select(c => c.Id)); SelectionChanged?.Invoke(); }
    public void DeleteSlides() { var t = SlideTargets; EditDoc("Slaytı sil", () => { foreach (var i in t) ElementOps.RemoveSlide(Doc, i); if (Doc.Slides.Count == 0) Doc.Slides.Add(LayoutCatalog.Create("baslik", Doc)); }, Doc.Slides.Select(s => s.Id).ToList()); }
    public void MoveSlides(int target) { var t = SlideTargets; EditDoc("Slaytları taşı", () => ElementOps.MoveSlides(Doc, t, target), Doc.Slides.Where(s => s.SectionStart != null || t.Contains(s.Id) || true).Select(s => s.Id).ToList()); }
    public void MoveSlideBy(int d) { int i = Doc.Slides.FindIndex(s => s.Id == SlideTargets[0]); int e = Doc.Slides.FindIndex(s => s.Id == SlideTargets[^1]); if (d < 0 ? i > 0 : e < Doc.Slides.Count - 1) MoveSlides(d < 0 ? i - 1 : e + 2); }
    public void HideSlides() { var t = SlideTargets; bool h = !Doc.FindSlide(t[0])!.Hidden; EditDoc(h ? "Slaytı gizle" : "Slaytı göster", () => { foreach (var i in t) Doc.FindSlide(i)!.Hidden = h; }, t); }
    public void SetSection(string? name) => Edit("Bölüm", () => Current.SectionStart = string.IsNullOrWhiteSpace(name) ? null : name.Trim());

    // ---- nesne ----
    public void Add(SlideElement e, string label, bool center = true) { if (e.Name.Length == 0) e.Name = e.KindName; if (center) { e.Move((Doc.Width - e.W) / 2 - e.X, (Doc.Height - e.H) / 2 - e.Y); int n = Current.Elements.Count(x => Math.Abs(x.X - e.X) < 1 && Math.Abs(x.Y - e.Y) < 1); if (n > 0) e.Move(14 * n, 14 * n); } Edit(label, () => Current.Elements.Add(e)); Select(e.Id); }
    public double K => Math.Min(Doc.Width / 960, Doc.Height / 540);
    public void AddText(TextRole role) { var t = Doc.Theme; var (n, sz, h, f) = role switch { TextRole.Title => ("Başlık", t.TitleSize, 60d, "+h"), TextRole.Subtitle => ("Alt başlık", t.SubtitleSize, 36, "+b"), TextRole.Body => ("Gövde metni", t.BodySize, 120, "+b"), _ => ("Metin", t.BodySize, 40, "+b") }; var e = El.Text(L.T(n), 0, 0, (role == TextRole.None ? 300 : 640) * K, h * K, El.St(sz * K, role == TextRole.Subtitle ? "text2" : "text", role == TextRole.Title && t.TitleBold, f), role: role); e.Text.InsetL = e.Text.InsetR = 7.2; e.Text.InsetT = e.Text.InsetB = 3.6; Add(e, "Metin ekle"); }
    public ShapeElement NewShape(string geo) { var t = Doc.Theme; var s = El.Shape(geo, 0, 0, (geo is "ellipse" or "star5" or "donut" or "smileyFace" ? 130 : 190) * K, 130 * K, t.ShapeFill.Clone(), t.ShapeStroke?.Clone()); var on = ColorMath.Contrast(t.ShapeFill.Color.Resolve(t) & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? "#FFFFFF" : "#12151C"; s.Name = ShapeCatalog.NameOf(geo); s.Text = TextBody.From("", El.St(t.BodySize * K, on), HAlign.Center, VAlign.Middle); if (PresetShapes.DefaultAdjust(geo) is { Count: > 0 } a) s.Adjust = a; return s; }
    public ImageElement AddImage(string file, Pt? at = null) { var a = Media.AddFile(file); return PlaceImage(a, at); }
    public ImageElement PlaceImage(MediaAsset a, Pt? at = null)
    {
        double k = Math.Min(1, Math.Min(Doc.Width * .6 / Math.Max(1, a.Width), Doc.Height * .7 / Math.Max(1, a.Height))); if (a.Ext == "svg") k = Math.Min(Doc.Width * .35 / Math.Max(1, a.Width), Doc.Height * .5 / Math.Max(1, a.Height)); var e = new ImageElement { MediaId = a.Id, W = a.Width * k, H = a.Height * k, Name = a.FileName, AltText = System.IO.Path.GetFileNameWithoutExtension(a.FileName) };
        var ph = Current.Elements.OfType<ShapeElement>().FirstOrDefault(s => s.Name == "Görsel alanı"); if (ph != null) { e.Bounds = ph.Bounds; e.CropToFill(a.Width, a.Height); Edit("Görsel ekle", () => { Current.Elements[Current.Elements.IndexOf(ph)] = e; }); Select(e.Id); return e; }
        if (at is { } p) { e.X = p.X - e.W / 2; e.Y = p.Y - e.H / 2; } Add(e, "Görsel ekle", at == null); return e;
    }
    public MediaElement AddMedia(string file, bool link = false) { var a = Media.AddFile(file, link); bool v = a.Kind == MediaKind.Video; var e = new MediaElement { MediaId = a.Id, IsVideo = v, W = (v ? 480 : 64) * K, H = (v ? 270 : 64) * K, Name = a.FileName }; Add(e, v ? "Video ekle" : "Ses ekle"); return e; }
    public void AddFiles(IEnumerable<string> files, Pt? at = null) { foreach (var f in files) switch (MediaStore.KindOf(f)) { case MediaKind.Image: AddImage(f, at); break; case MediaKind.Video or MediaKind.Audio: AddMedia(f); break; default: throw new NotSupportedException($"{L.T("Desteklenmeyen dosya türü")}: {System.IO.Path.GetExtension(f)}"); } }
    public void AddDiagram(string id, List<DiagramItem> it) { var g = SlideGenius.Core.Diagrams.DiagramFactory.Create(id, it, new(60 * K, 110 * K, Doc.Width - 120 * K, Doc.Height - 170 * K), Doc.Theme); Edit("Diyagram ekle", () => Current.Elements.Add(g)); Select(g.Id); }
    public void Delete() { var ids = Selected.Where(e => !e.Locked).Select(e => e.Id).ToList(); if (ids.Count > 0) Edit("Sil", () => { foreach (var i in ids) Current.ContainerOf(i)?.RemoveAll(e => e.Id == i); Current.Elements.RemoveAll(e => e is GroupElement { Children.Count: 0 }); Current.Animations.RemoveAll(a => Current.Elements.All(e => e.Id != a.TargetId)); }); }
    public void Copy() { var l = Current.Elements.Where(e => Sel.Contains(e.Id)).ToList(); if (l.Count == 0) l = Selected.ToList(); if (l.Count == 0) return; _clip = Json.To(l); _clipDoc = Json.To(Doc.Media.Where(m => l.SelectMany(e => e.MediaIds()).Contains(m.Id)).Select(m => { var c = Json.Clone(m); c.LinkedPath = Media.GetPath(m); return c; }).ToList()); } public bool HasClip => _clip != null;
    public void Paste(double off = 16)
    {
        if (_clip == null) return; var l = Json.From<List<SlideElement>>(_clip); var map = new Dictionary<string, string>(); Edit("Yapıştır", () => { foreach (var m in Json.From<List<MediaAsset>>(_clipDoc!)) if (Doc.FindMedia(m.Id) == null && m.LinkedPath != null && File.Exists(m.LinkedPath)) { using var f = File.OpenRead(m.LinkedPath); map[m.Id] = Media.Add(f, m.FileName, m.Kind).Id; } ElementOps.FreshIds(l); foreach (var e in l.SelectMany(e => e.SelfAndDescendants())) { if (e is ImageElement i && map.TryGetValue(i.MediaId, out var a)) i.MediaId = a; if (e is MediaElement q && map.TryGetValue(q.MediaId, out var b)) q.MediaId = b; } foreach (var e in l) { bool same = Current.Elements.Any(x => Math.Abs(x.X - e.X) < 1 && Math.Abs(x.Y - e.Y) < 1); if (same) e.Move(off, off); Current.Elements.Add(e); } }); Select(l.Select(e => e.Id).ToArray());
    }
    public void Duplicate() { Copy(); Paste(); } public void Cut() { Copy(); Delete(); }
    public void Group() { GroupElement? g = null; Edit("Grupla", () => g = ElementOps.Group(Current, Sel)); if (g != null) Select(g.Id); } public void Ungroup() { var r = new List<string>(); var ids = Selected.OfType<GroupElement>().Select(g => g.Id).ToList(); if (ids.Count == 0) return; Edit("Grubu çöz", () => { foreach (var i in ids) r.AddRange(ElementOps.Ungroup(Current, i).Select(e => e.Id)); }); Select([.. r]); }
    public void Order(ElementOps.ZMove m) => Edit("Katman sırası", () => ElementOps.Reorder(Current, Sel, m)); public void Align(ElementOps.AlignMode m) => Edit("Hizala", () => ElementOps.Align(Selected.Where(e => !e.Locked).ToList(), m, new(0, 0, Doc.Width, Doc.Height)));
    public void ApplyText(Func<TextStyle, TextStyle> f, string label = "Metin biçimi", string? key = null) => EditSel(label, e => { foreach (var t in e.TextBodies()) t.ApplyStyle(f); }, key);
    public void ApplyPara(Action<Paragraph> f, string label = "Paragraf") => EditSel(label, e => { foreach (var t in e.TextBodies()) foreach (var p in t.Paragraphs) f(p); });
    public void ApplyTheme(Theme t, bool resetBg) => EditDoc("Tema değiştir", () => ThemeCatalog.Apply(Doc, t, resetBg), Doc.Slides.Select(s => s.Id).ToList());
    public void ApplyBrand(BrandKit b)
    {
        EditDoc("Marka kitini uygula", () =>
        {
            Doc.Theme = b.ToTheme(Doc.Theme); Doc.Settings.Footer = b.Footer; Doc.Settings.ShowSlideNumbers = b.SlideNumbers; foreach (var s in Doc.Slides) s.Elements.RemoveAll(e => e.Name == "Marka logosu"); if (b.LogoPath == null || !File.Exists(b.LogoPath)) return; var a = Media.AddFile(b.LogoPath); double h = b.LogoSize * K * .5, w = h * a.Width / Math.Max(1, a.Height), m = 24 * K;
            foreach (var s in Doc.Slides.Skip(b.SkipLogoOnCover ? 1 : 0)) s.Elements.Add(new ImageElement { Name = "Marka logosu", MediaId = a.Id, W = w, H = h, X = b.LogoPosition.StartsWith("sag") ? Doc.Width - m - w : m, Y = b.LogoPosition.EndsWith("ust") ? m : Doc.Height - m - h, Locked = true });
        }, Doc.Slides.Select(s => s.Id).ToList());
    }
    public int Replace(string a, string b, bool matchCase)
    {
        int n = 0; if (a.Length == 0) return 0; var c = matchCase ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase; EditDoc("Bul ve değiştir", () => { foreach (var t in Doc.Slides.SelectMany(s => s.Elements).SelectMany(e => e.TextBodies())) for (int p = 0; p < t.Paragraphs.Count; p++) { int i = 0; while ((i = t.Paragraphs[p].Text.IndexOf(a, i, c)) >= 0) { var st = t.Paragraphs[p].StyleAt(i + 1); t.Delete(new(p, i), new(p, i + a.Length)); t.Insert(new(p, i), b, st); i += b.Length; n++; } } }, Doc.Slides.Select(s => s.Id).ToList()); return n;
    }
    public List<(string Slide, string Elem, string Text)> FindText(string q, bool matchCase = false) => q.Length == 0 ? [] : Doc.Slides.SelectMany(s => s.AllElements().Where(e => e is ShapeElement or TableElement && e.TextBodies().Any(t => t.PlainText.Contains(q, matchCase ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase))).Select(e => (s.Id, e.Id, e.TextBodies().First(t => t.PlainText.Contains(q, StringComparison.CurrentCultureIgnoreCase)).PlainText))).ToList();

    // ---- kayıt ----
    public void Save(string path) { long rev = H.Revision; Doc.Modified = DateTime.UtcNow; S.Projects.Save(Doc, Media, path, ProjectService.Thumbnail(Doc, Images)); S.Projects.AddVersion(Doc, "Kaydetme"); Path = path; _saved = _rec = rev; S.Projects.ClearRecovery(Doc.Id); S.Store.Touch(path, Doc.Title, Doc.Slides.Count); }
    /// <summary>Arayüzü bekletmeden kaydeder: durum kopyalanır, dosya arka planda yazılır.</summary>
    public async Task SaveAsync(string path, bool version = true) { long rev = H.Revision; var json = Json.To(Doc); var snap = Json.From<Presentation>(json); await Task.Run(() => { var img = new ImageCache(new MediaStore(S.Paths, snap)); S.Projects.Save(snap, new MediaStore(S.Paths, snap), path, ProjectService.Thumbnail(snap, img)); if (version) S.Projects.AddVersion(snap, version ? "Kaydetme" : "Otomatik"); }); Path = path; _saved = rev; if (H.Revision == rev) { _rec = rev; S.Projects.ClearRecovery(Doc.Id); } S.Store.Touch(path, Doc.Title, Doc.Slides.Count); }
    /// <summary>Değişiklik varsa kurtarma kopyası yazar.</summary>
    public async Task<bool> RecoverTickAsync() { if (H.Revision == _rec || !Dirty) return false; _rec = H.Revision; var json = Json.To(Doc); var p = Path; await Task.Run(() => S.Projects.WriteRecovery(json, Doc.Id, p)); return true; }
    public void MarkDirty() => _saved = -1; public void Discard() { _saved = H.Revision; S.Projects.ClearRecovery(Doc.Id); }
}
