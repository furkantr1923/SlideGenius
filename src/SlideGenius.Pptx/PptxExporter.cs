using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using SkiaSharp;
using SlideGenius.Core.Model;
using SlideGenius.Rendering;
using static SlideGenius.Pptx.Dml;

namespace SlideGenius.Pptx;

public sealed class ExportOptions
{
    /// <summary>Boşsa bütün slaytlar.</summary>
    public HashSet<string>? SlideIds { get; set; }
    /// <summary>PowerPoint'te bulunmayabilecek yazı tiplerini Office yazı tipleriyle değiştirir.</summary>
    public bool OfficeSafeFonts { get; set; }
    public bool IncludeNotes { get; set; } = true;
}
public sealed class ExportReport
{
    public List<string> Warnings { get; } = [];
    public int Slides, Texts, Shapes, Images, Tables, Charts, Media, Animations, Transitions;
    public int ExpectedAnimations;
    public void Warn(string w) { if (!Warnings.Contains(w)) Warnings.Add(w); }
}

/// <summary>Sunumu düzenlenebilir PPTX dosyasına yazar: metin metin, tablo tablo, grafik grafik kalır.</summary>
public sealed class PptxExporter
{
    readonly Presentation _d; readonly ImageCache _img; readonly RenderContext _ctx; readonly SlideRenderer _rr; readonly ExportOptions _o; readonly ExportReport _rep = new();
    readonly Dictionary<string, MediaDataPart> _mediaParts = []; readonly Dictionary<string, (byte[] Data, PartTypeInfo Type)> _imgData = [];
    PptxExporter(Presentation d, ImageCache img, ExportOptions o) { _d = d; _img = img; _o = o; _ctx = new RenderContext { Doc = d, Images = img, ImageMax = 4096 }; _rr = new(_ctx); }

    static readonly Dictionary<string, string> Safe = new(StringComparer.OrdinalIgnoreCase)
    { ["Inter"] = "Segoe UI", ["Poppins"] = "Century Gothic", ["Playfair Display"] = "Georgia", ["DM Sans"] = "Segoe UI", ["Space Grotesk"] = "Bahnschrift", ["Manrope"] = "Segoe UI", ["Oswald"] = "Impact", ["Lora"] = "Cambria", ["Sora"] = "Century Gothic", ["Outfit"] = "Century Gothic", ["Fraunces"] = "Constantia", ["Plus Jakarta Sans"] = "Segoe UI", ["Archivo"] = "Arial", ["Archivo Black"] = "Arial Black", ["Roboto Slab"] = "Rockwell", ["JetBrains Mono"] = "Consolas", ["DM Serif Display"] = "Georgia", ["Barlow Condensed"] = "Bahnschrift" };

    public static ExportReport Export(Presentation doc, ImageCache images, string path, ExportOptions? opt = null, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        opt ??= new(); var d = Json.Clone(doc); if (opt.SlideIds != null) d.Slides.RemoveAll(s => !opt.SlideIds.Contains(s.Id));
        if (d.Slides.Count == 0) throw new InvalidOperationException("Dışa aktarılacak slayt yok."); var x = new PptxExporter(d, images, opt); if (opt.OfficeSafeFonts) x.SwapFonts();
        var tmp = path + ".tmp"; try { using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.ReadWrite)) x.Write(fs, progress, ct); File.Move(tmp, path, true); } finally { if (File.Exists(tmp)) File.Delete(tmp); }
        return x._rep;
    }
    void SwapFonts()
    {
        string S(string f) => Safe.GetValueOrDefault(f, f); _d.Theme.HeadingFont = S(_d.Theme.HeadingFont); _d.Theme.BodyFont = S(_d.Theme.BodyFont);
        foreach (var b in _d.Slides.SelectMany(s => s.Elements).SelectMany(e => e.TextBodies())) b.ApplyStyle(s => s with { Font = S(s.Font) });
    }
    static void Put(OpenXmlPart p, string xml) { using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml)); p.FeedData(ms); }
    const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"; static readonly string Ns = $"xmlns:a=\"{NsA}\" xmlns:r=\"{NsR}\" xmlns:p=\"{NsP}\"";

    void Write(Stream fs, IProgress<double>? progress, CancellationToken ct)
    {
        using var doc = PresentationDocument.Create(fs, PresentationDocumentType.Presentation); var pp = doc.AddPresentationPart(); var fonts = new HashSet<string>();
        var master = pp.AddNewPart<SlideMasterPart>("rIdM"); var theme = master.AddNewPart<ThemePart>("rIdT"); Put(theme, ThemeXml(_d.Theme)); pp.AddPart(theme, "rIdTheme");
        var lTitle = master.AddNewPart<SlideLayoutPart>("rId1"); var lBody = master.AddNewPart<SlideLayoutPart>("rId2"); var lBlank = master.AddNewPart<SlideLayoutPart>("rId3"); foreach (var l in new[] { lTitle, lBody, lBlank }) l.AddPart(master, "rIdM");
        double W = _d.Width, H = _d.Height; var th = _d.Theme;
        string Ph(int id, string name, string ph, Rect r, string prompt, int sz, bool bold = false, string anchor = "t") => $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph {ph}/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{E(r.X)}\" y=\"{E(r.Y)}\"/><a:ext cx=\"{E(r.W)}\" cy=\"{E(r.H)}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr anchor=\"{anchor}\"/><a:lstStyle/><a:p><a:r><a:rPr lang=\"tr-TR\" sz=\"{sz * 100}\"{(bold ? " b=\"1\"" : "")}/><a:t>{prompt}</a:t></a:r></a:p></p:txBody></p:sp>";
        string Fields(int id) => Field(id, "sldNum", "Slayt Numarası", 12, "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr lang=\"tr-TR\" sz=\"1100\"/><a:t>‹#›</a:t></a:fld>", new(W - 90, H - 30, 66, 18), "r") + Field(id + 1, "ftr", "Alt Bilgi", 11, "<a:endParaRPr lang=\"tr-TR\" sz=\"1100\"/>", new(36, H - 30, W * .6, 18), "l");
        string Field(int id, string t, string n, int idx, string c, Rect r, string al) => $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{n}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"{t}\" sz=\"quarter\" idx=\"{idx}\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{E(r.X)}\" y=\"{E(r.Y)}\"/><a:ext cx=\"{E(r.W)}\" cy=\"{E(r.H)}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr algn=\"{al}\"/>{c}</a:p></p:txBody></p:sp>";
        const string Tree = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";
        var rt = new Rect(48, 32, W - 96, 64); var rb = new Rect(48, 120, W - 96, Math.Max(20, H - 170)); int ts = (int)th.TitleSize, bs = (int)th.BodySize;
        string Layout(string type, string name, string shapes) => $"{Head}<p:sldLayout {Ns} type=\"{type}\" preserve=\"1\"><p:cSld name=\"{name}\"><p:spTree>{Tree}{shapes}{Fields(20)}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";
        Put(lTitle, Layout("title", "Başlık Slaydı", Ph(2, "Başlık", "type=\"ctrTitle\"", new(48, H * .3, W - 96, 110), "Başlık", ts + 8, th.TitleBold, "b") + Ph(3, "Alt Başlık", "type=\"subTitle\" idx=\"1\"", new(48, H * .3 + 120, W - 96, 60), "Alt başlık", (int)th.SubtitleSize)));
        Put(lBody, Layout("obj", "Başlık ve İçerik", Ph(2, "Başlık", "type=\"title\"", rt, "Başlık", ts, th.TitleBold, "ctr") + Ph(3, "İçerik", "idx=\"1\"", rb, "Metin", bs))); Put(lBlank, Layout("blank", "Boş", ""));
        string Lvls(double size, bool bullets, string f) => string.Concat(Enumerable.Range(1, 9).Select(i => $"<a:lvl{i}pPr marL=\"{(bullets ? E(i * 18) : 0)}\" indent=\"{(bullets ? -E(18) : 0)}\" algn=\"l\"><a:lnSpc><a:spcPct val=\"100000\"/></a:lnSpc>{(bullets ? "<a:buFont typeface=\"Arial\"/><a:buChar char=\"•\"/>" : "<a:buNone/>")}<a:defRPr sz=\"{(int)(Math.Max(10, size - (i - 1) * 2) * 100)}\" kern=\"1200\"{(f == "+mj-lt" && th.TitleBold ? " b=\"1\"" : "")}><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"{f}\"/></a:defRPr></a:lvl{i}pPr>"));
        Put(master, $"{Head}<p:sldMaster {Ns}><p:cSld>{Bg(_d.Theme.Background, master)}<p:spTree>{Tree}{Ph(2, "Başlık", "type=\"title\"", rt, "Başlık", ts, th.TitleBold, "ctr")}{Ph(3, "Metin", "type=\"body\" idx=\"1\"", rb, "Metin", bs)}{Fields(4).Replace(" idx=\"12\"", " idx=\"4\"").Replace(" idx=\"11\"", " idx=\"3\"")}</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/><p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/><p:sldLayoutId id=\"2147483651\" r:id=\"rId3\"/></p:sldLayoutIdLst><p:txStyles><p:titleStyle>{Lvls(ts, false, "+mj-lt").Split("<a:lvl2pPr")[0]}</p:titleStyle><p:bodyStyle>{Lvls(bs, true, "+mn-lt")}</p:bodyStyle><p:otherStyle>{Lvls(18, false, "+mn-lt")}</p:otherStyle></p:txStyles></p:sldMaster>");

        NotesMasterPart? nm = null; if (_o.IncludeNotes && _d.Slides.Any(s => s.Notes.Length > 0))
        {
            nm = pp.AddNewPart<NotesMasterPart>("rIdNM"); var t2 = nm.AddNewPart<ThemePart>("rId1"); Put(t2, ThemeXml(new Theme()).Replace("name=\"SlideGenius\"", "name=\"Notlar\""));
            Put(nm, $"{Head}<p:notesMaster {Ns}><p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>{Tree}{NotesImg(W, H)}{Ph(3, "Notlar", "type=\"body\" sz=\"quarter\" idx=\"1\"", new(54, 410, 432, 330), "Notlar", 12)}</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/><p:notesStyle><a:lvl1pPr><a:defRPr sz=\"1200\"/></a:lvl1pPr></p:notesStyle></p:notesMaster>");
        }
        var sldIds = new StringBuilder(); var secs = new List<(string Name, List<int> Ids)>(); int n = 0;
        foreach (var s in _d.Slides)
        {
            ct.ThrowIfCancellationRequested(); var sp = pp.AddNewPart<SlidePart>($"rIdS{n + 1}"); bool first = n == 0 && s.Elements.OfType<ShapeElement>().Any(e => e.Role == TextRole.Subtitle); bool hasT = s.Elements.OfType<ShapeElement>().Any(e => e.Role == TextRole.Title && !e.Text.IsEmpty);
            var layout = first && hasT ? lTitle : hasT || s.Elements.OfType<ShapeElement>().Any(e => e.Role == TextRole.Body) ? lBody : lBlank; sp.AddPart(layout, "rIdL"); new SlideWriter(this, sp, s, n, layout == lTitle, layout == lBlank).Write();
            if (nm != null && s.Notes.Length > 0)
            {
                var np = sp.AddNewPart<NotesSlidePart>("rIdN"); np.AddPart(nm, "rId1"); np.AddPart(sp, "rId2"); var paras = string.Concat(s.Notes.Replace("\r", "").Split('\n').Select(l => l.Length == 0 ? "<a:p><a:endParaRPr lang=\"tr-TR\"/></a:p>" : $"<a:p><a:r><a:rPr lang=\"tr-TR\"/><a:t>{X(l)}</a:t></a:r></a:p>"));
                Put(np, $"{Head}<p:notes {Ns}><p:cSld><p:spTree>{Tree}<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Slayt\"/><p:cNvSpPr><a:spLocks noGrp=\"1\" noRot=\"1\" noChangeAspect=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"sldImg\"/></p:nvPr></p:nvSpPr><p:spPr/></p:sp><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Notlar\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>{paras}</p:txBody></p:sp></p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:notes>");
            }
            if (s.SectionStart != null || secs.Count == 0) secs.Add((s.SectionStart ?? "Varsayılan Bölüm", [])); secs[^1].Ids.Add(256 + n); sldIds.Append($"<p:sldId id=\"{256 + n}\" r:id=\"rIdS{n + 1}\"/>"); n++; _rep.Slides = n; progress?.Report(n / (double)_d.Slides.Count);
        }
        var secXml = _d.Slides.Any(s => s.SectionStart != null) ? $"<p:extLst><p:ext uri=\"{{521415D9-36F7-43E2-AB2F-B90AF26B5E84}}\"><p14:sectionLst xmlns:p14=\"{NsP14}\">{string.Concat(secs.Select(s => $"<p14:section name=\"{X(s.Name)}\" id=\"{{{Guid.NewGuid().ToString().ToUpperInvariant()}}}\"><p14:sldIdLst>{string.Concat(s.Ids.Select(i => $"<p14:sldId id=\"{i}\"/>"))}</p14:sldIdLst></p14:section>"))}</p14:sectionLst></p:ext></p:extLst>" : "";
        Put(pp, $"{Head}<p:presentation {Ns} saveSubsetFonts=\"1\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rIdM\"/></p:sldMasterIdLst>{(nm != null ? "<p:notesMasterIdLst><p:notesMasterId r:id=\"rIdNM\"/></p:notesMasterIdLst>" : "")}<p:sldIdLst>{sldIds}</p:sldIdLst><p:sldSz cx=\"{E(W)}\" cy=\"{E(H)}\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/><p:defaultTextStyle>{Lvls(18, false, "+mn-lt")}</p:defaultTextStyle>{secXml}</p:presentation>");
        var pr = pp.AddNewPart<PresentationPropertiesPart>("rIdPP"); Put(pr, $"{Head}<p:presentationPr {Ns}>{(_d.Settings.Loop ? "<p:showPr loop=\"1\"><p:present/></p:showPr>" : "")}</p:presentationPr>"); Put(pp.AddNewPart<ViewPropertiesPart>("rIdVP"), $"{Head}<p:viewPr {Ns}/>"); Put(pp.AddNewPart<TableStylesPart>("rIdTS"), $"{Head}<a:tblStyleLst xmlns:a=\"{NsA}\" def=\"{{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}}\"/>");
        doc.PackageProperties.Title = _d.Title; doc.PackageProperties.Creator = _d.Author.Length > 0 ? _d.Author : "SlideGenius"; doc.PackageProperties.Created = _d.Created; doc.PackageProperties.Modified = DateTime.UtcNow; var app = doc.AddExtendedFilePropertiesPart(); Put(app, $"{Head}<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Application>SlideGenius</Application><Slides>{n}</Slides></Properties>");
        using (var bmp = _rr.Render(_d.Slides[0], 256)) using (var data = bmp.Encode(SKEncodedImageFormat.Jpeg, 80)) { var tp = doc.AddThumbnailPart(ThumbnailPartType.Jpeg); using var s = data.AsStream(); tp.FeedData(s); }
        foreach (var f in _d.Slides.SelectMany(s => s.Elements).SelectMany(e => e.TextBodies()).SelectMany(b => b.Paragraphs).SelectMany(p => p.Runs).Select(r => _d.Theme.ResolveFont(r.Style.Font)).Distinct()) if (Safe.ContainsKey(f)) fonts.Add(f);
        if (fonts.Count > 0) _rep.Warn($"Yazı tipleri PPTX içine gömülmez: {string.Join(", ", fonts.Order())}. Dosya başka bilgisayarda açılacaksa bu yazı tiplerini kurun ya da \"Office yazı tipleriyle\" seçeneğini kullanın.");
    }
    static string NotesImg(double w, double h) { double k = Math.Min(432 / w, 300 / h); return $"<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Slayt\"/><p:cNvSpPr><a:spLocks noGrp=\"1\" noRot=\"1\" noChangeAspect=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"sldImg\" idx=\"2\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{E(270 - w * k / 2)}\" y=\"{E(60)}\"/><a:ext cx=\"{E(w * k)}\" cy=\"{E(h * k)}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/><a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"BBBBBB\"/></a:solidFill></a:ln></p:spPr></p:sp>"; }
    static string ThemeXml(Theme t)
    {
        string C(string tag, string s) => $"<a:{tag}><a:srgbClr val=\"{t.GetSlot(s):X6}\"/></a:{tag}>"; string F(string tag, string f) => $"<a:{tag}><a:latin typeface=\"{X(f)}\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:{tag}>"; const string ph = "<a:schemeClr val=\"phClr\"/>", sf = $"<a:solidFill>{ph}</a:solidFill>";
        return $"{Head}<a:theme xmlns:a=\"{NsA}\" name=\"SlideGenius\"><a:themeElements><a:clrScheme name=\"{X(t.Name)}\">{C("dk1", "text")}{C("lt1", "bg")}{C("dk2", "text2")}{C("lt2", "bg2")}{string.Concat(Enumerable.Range(1, 6).Select(i => C("accent" + i, "accent" + i)))}{C("hlink", "link")}{C("folHlink", "accent5")}</a:clrScheme><a:fontScheme name=\"{X(t.Name)}\">{F("majorFont", t.HeadingFont)}{F("minorFont", t.BodyFont)}</a:fontScheme><a:fmtScheme name=\"Office\"><a:fillStyleLst>{sf}{sf}{sf}</a:fillStyleLst><a:lnStyleLst><a:ln w=\"6350\">{sf}</a:ln><a:ln w=\"12700\">{sf}</a:ln><a:ln w=\"19050\">{sf}</a:ln></a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst><a:bgFillStyleLst>{sf}{sf}{sf}</a:bgFillStyleLst></a:fmtScheme></a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>";
    }
    string Bg(Fill f, OpenXmlPart part)
    {
        var x = f.Kind switch { FillKind.Solid => Solid(f.Color), FillKind.Gradient when f.Stops?.Count > 1 => Gradient(f, 1), FillKind.Image => ImageFill(f, part, _d.Width, _d.Height, 1) ?? Solid("bg"), _ => Solid("bg") };
        return $"<p:bg><p:bgPr>{x}<a:effectLst/></p:bgPr></p:bg>";
    }
    string? ImageFill(Fill f, OpenXmlPart part, double w, double h, double op)
    {
        if (_d.FindMedia(f.MediaId) is not { } a || AddImage(part, a, out _) is not { } rid) return null; int l = 0, t = 0; if (_img.SizeOf(a) is { } z && z.Height > 0) { double i = z.Width / z.Height, b = w / h; if (i > b) l = (int)((1 - b / i) / 2 * 100000); else t = (int)((1 - i / b) / 2 * 100000); } int al = (int)(f.ImageAlpha * op * 1000);
        return $"<a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"{rid}\">{(al < 100000 ? $"<a:alphaModFix amt=\"{al}\"/>" : "")}</a:blip><a:srcRect l=\"{l}\" t=\"{t}\" r=\"{l}\" b=\"{t}\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";
    }
    /// <summary>Görseli parçaya ekler; aynı görsel pakette bir kez saklanır.</summary>
    string? AddImage(OpenXmlPart part, MediaAsset a, out string? svgRel)
    {
        svgRel = null; var path = _img.Media.GetPath(a); if (path == null) { _rep.Warn($"Eksik medya dosyası atlandı: {a.FileName}"); return null; }
        if (!_imgData.TryGetValue(a.Id, out var d))
        {
            switch (a.Ext)
            {
                case "png": d = (File.ReadAllBytes(path), ImagePartType.Png); break; case "jpg" or "jpeg": d = (File.ReadAllBytes(path), ImagePartType.Jpeg); break; case "gif": d = (File.ReadAllBytes(path), ImagePartType.Gif); break;
                default: { var z = _img.SizeOf(a) ?? new(800, 600); double k = a.Ext == "svg" ? Math.Max(1, 1200 / Math.Max(1, Math.Max(z.Width, z.Height))) : 1; using var b = new SKBitmap(Math.Max(1, (int)(z.Width * k)), Math.Max(1, (int)(z.Height * k))); using var c = new SKCanvas(b); c.Clear(SKColors.Transparent); if (!_img.Draw(c, a, new(0, 0, b.Width, b.Height), 0, 0, 0, 0, null, 8192)) return null; c.Flush(); using var e = b.Encode(SKEncodedImageFormat.Png, 100); d = (e.ToArray(), ImagePartType.Png); break; }
            }
            _imgData[a.Id] = d;
        }
        if (a.Ext == "svg") { var sp = NewImage(part, ImagePartType.Svg); using (var f = File.OpenRead(path)) sp.FeedData(f); svgRel = part.GetIdOfPart(sp); }
        var key = a.Id; if (_shared.TryGetValue(key, out var ex)) { return part.Parts.FirstOrDefault(p => p.OpenXmlPart == ex).RelationshipId ?? part.CreateRelationshipToPart(ex); }
        var ip = NewImage(part, d.Type); using (var ms = new MemoryStream(d.Data)) ip.FeedData(ms); _shared[key] = ip; _rep.Images++; return part.GetIdOfPart(ip);
    }
    readonly Dictionary<string, ImagePart> _shared = [];
    static ImagePart NewImage(OpenXmlPart p, PartTypeInfo t) => p switch { SlidePart s => s.AddImagePart(t), SlideMasterPart m => m.AddImagePart(t), _ => throw new NotSupportedException() };

    sealed class SlideWriter(PptxExporter x, SlidePart part, Slide s, int index, bool titleLayout, bool blank)
    {
        int _id = 1; bool _title, _sub, _body; readonly Dictionary<string, int> _ids = []; readonly List<(MediaElement, int)> _media = []; readonly string _lang = x._d.Settings.Language; int _ph = 30;
        string Link(string url) { if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) u = new Uri("https://" + url); return part.AddHyperlinkRelationship(u, true).Id; }
        public void Write()
        {
            foreach (var e in s.AllElements()) _ids[e.Id] = ++_id; bool morph = s.Transition.Kind == TransitionKind.Morph || (index + 1 < x._d.Slides.Count && x._d.Slides[index + 1].Transition.Kind == TransitionKind.Morph);
            var sb = new StringBuilder(); foreach (var e in s.Elements) sb.Append(Element(e, 1, morph));
            var (num, foot) = SlideRenderer.FooterElements(x._d, index); if (foot != null) sb.Append(Shape(foot, 1, false, ++_id)); if (num != null) sb.Append(Shape(num, 1, false, ++_id));
            var tr = TimingWriter.Transition(s.Transition, out _); if (s.Transition.Kind != TransitionKind.None) x._rep.Transitions++;
            var tm = TimingWriter.Timing(s, x._d.Width, x._d.Height, _ids, _media, out int wrote); x._rep.Animations += wrote; x._rep.ExpectedAnimations += s.Animations.Count(a => s.Elements.Any(e => e.Id == a.TargetId));
            foreach (var a in s.Animations.Where(a => a.EditorOnly)) x._rep.Warn($"Slayt {index + 1}: \"{SlideGenius.Core.Animation.AnimationTimeline.NameOf(a.Effect, a.Category)}\" efektinin PowerPoint karşılığı yok, dosyaya yazılmadı.");
            if (s.Transition.Kind == TransitionKind.Morph) x._rep.Warn("Morph geçişi PowerPoint 2019 ve sonrasında oynar; eski sürümlerde Solma olarak görünür.");
            Put(part, $"{Head}<p:sld {Ns}{(s.Hidden ? " show=\"0\"" : "")}><p:cSld>{(s.Background != null ? x.Bg(s.Background, part) : "")}<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>{sb}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>{tr}{tm}</p:sld>");
        }
        string Nv(SlideElement e, int id, bool morph) => $"<p:cNvPr id=\"{id}\" name=\"{X(morph ? "!!" + (e.MorphKey ?? e.Id) : e.Name.Length > 0 ? $"{e.Name} {id}" : $"{e.KindName} {id}")}\"{(string.IsNullOrEmpty(e.AltText) ? "" : $" descr=\"{X(e.AltText)}\"")}{(e.Hidden ? " hidden=\"1\"" : "")}/>";
        string FillXml(Fill f, double op, double w, double h) => f.Kind switch { FillKind.Solid => Solid(f.Color, op), FillKind.Gradient when f.Stops?.Count > 1 => Gradient(f, op), FillKind.Image => x.ImageFill(f, part, w, h, op) ?? "<a:noFill/>", _ => "<a:noFill/>" };
        string Element(SlideElement e, double op, bool morph)
        {
            op *= e.Opacity / 100; int id = _ids[e.Id];
            switch (e)
            {
                case ShapeElement h: return Shape(h, op, morph, id);
                case ConnectorElement c: return Connector(c, op, morph, id);
                case ImageElement i: return Image(i, op, morph, id);
                case IconElement i: { using var p = new SKPath(IconLibrary.GetPath(i.Icon)); x._rep.Shapes++; return Free(i, id, morph, CustGeom(p, 24, 24, false), "<a:noFill/>", Line(new Stroke(i.Color, i.LineWidth * Math.Min(i.W, i.H) / 24), op, round: true), op); }
                case FreeformElement f: { using var p = SlideRenderer.FreeformPath(f); p.Transform(SKMatrix.CreateTranslation((float)-f.X, (float)-f.Y)); x._rep.Shapes++; return Free(f, id, morph, CustGeom(p, f.W, f.H, f.Closed), FillXml(f.Fill, op, f.W, f.H), Line(f.Stroke, op, round: true), op); }
                case TableElement t: return Table(t, op, morph, id);
                case ChartElement c: return Chart(c, op, morph, id);
                case MediaElement m: return Media(m, op, morph, id);
                case GroupElement g: return $"<p:grpSp><p:nvGrpSpPr>{Nv(g, id, morph)}<p:cNvGrpSpPr>{(g.Locked ? "<a:grpSpLocks noMove=\"1\" noResize=\"1\"/>" : "")}</p:cNvGrpSpPr><p:nvPr/></p:nvGrpSpPr><p:grpSpPr>{Xfrm(g, inner: $"<a:chOff x=\"{E(g.X)}\" y=\"{E(g.Y)}\"/><a:chExt cx=\"{E(g.W)}\" cy=\"{E(g.H)}\"/>")}</p:grpSpPr>{string.Concat(g.Children.Select(c => Element(c, op, false)))}</p:grpSp>";
                default: return "";
            }
        }
        string Free(SlideElement e, int id, bool morph, string geo, string fill, string ln, double op) => $"<p:sp><p:nvSpPr>{Nv(e, id, morph)}<p:cNvSpPr>{Lock(e)}</p:cNvSpPr><p:nvPr/></p:nvSpPr><p:spPr>{Xfrm(e)}{geo}{fill}{ln}{Shadow(e.Shadow, op)}</p:spPr></p:sp>";
        static string Lock(SlideElement e) => e.Locked ? "<a:spLocks noMove=\"1\" noResize=\"1\"/>" : "";
        string Shape(ShapeElement h, double op, bool morph, int id)
        {
            string ph = "", field = ""; if (h.Role == TextRole.Title && !_title && !blank && !h.Text.IsEmpty) { _title = true; ph = titleLayout ? "<p:ph type=\"ctrTitle\"/>" : "<p:ph type=\"title\"/>"; } else if (h.Role == TextRole.Subtitle && !_sub && titleLayout && !h.Text.IsEmpty) { _sub = true; ph = "<p:ph type=\"subTitle\" idx=\"1\"/>"; } else if (h.Role == TextRole.Body && !_body && !titleLayout && !blank && !h.Text.IsEmpty) { _body = true; ph = "<p:ph idx=\"1\"/>"; }
            else if (h.Role == TextRole.SlideNumber) { ph = "<p:ph type=\"sldNum\" sz=\"quarter\" idx=\"12\"/>"; field = "slidenum"; } else if (h.Role == TextRole.Footer) ph = "<p:ph type=\"ftr\" sz=\"quarter\" idx=\"11\"/>"; _ph++;
            if (!h.Text.IsEmpty) x._rep.Texts++; if (!h.IsTextBox) x._rep.Shapes++; double scale = 1; if (!h.Text.IsEmpty) { var (l, _) = x._rr.LayoutOf(h); scale = l.Scale; if (l.Overflows) x._rep.Warn($"Slayt {index + 1}: \"{h.Text.PlainText.Split('\n')[0]}\" metni kutusundan taşıyor."); }
            string geo = h.CustomPath != null ? CustomGeo(h) : Prst(PresetShapes.Exists(h.Geometry) ? h.Geometry : "rect", h.Adjust), shp = h.Fill.Kind == FillKind.None && h.Stroke == null ? "" : Shadow(h.Shadow, op); string? tsh = shp == "" && h.Shadow != null ? Shadow(h.Shadow, op) : null; var paras = Paragraphs(h.Text, _lang, op, Link, field == "" ? null : field); if (tsh != null) paras = System.Text.RegularExpressions.Regex.Replace(paras, "(</a:solidFill>|<a:noFill/>)(?=(<a:highlight>.*?</a:highlight>)?<a:latin)", "$1" + tsh);
            return $"<p:sp><p:nvSpPr>{Nv(h, id, morph)}<p:cNvSpPr{(h.IsTextBox && ph == "" ? " txBox=\"1\"" : "")}>{(ph != "" ? "<a:spLocks noGrp=\"1\"/>" : Lock(h))}</p:cNvSpPr><p:nvPr>{ph}</p:nvPr></p:nvSpPr><p:spPr>{Xfrm(h)}{geo}{FillXml(h.Fill, op, h.W, h.H)}{Line(h.Stroke, op)}{shp}</p:spPr><p:txBody>{BodyPr(h.Text, scale)}<a:lstStyle/>{paras}</p:txBody></p:sp>";
        }
        static string CustomGeo(ShapeElement h) { using var p = SKPath.ParseSvgPathData(h.CustomPath) ?? new SKPath(); return CustGeom(p, h.PathW > 0 ? h.PathW : h.W, h.PathH > 0 ? h.PathH : h.H, true); }
        string Connector(ConnectorElement c, double op, bool morph, int id)
        {
            x._rep.Shapes++; string End(ArrowHead a, string t) => a == ArrowHead.None ? "" : $"<a:{t} type=\"{a.ToString().ToLowerInvariant()}\" w=\"med\" len=\"med\"/>"; var geo = c.Kind switch { ConnectorKind.Elbow => "bentConnector3", ConnectorKind.Curved => "curvedConnector3", _ => "line" }; string xf;
            if (c.Kind != ConnectorKind.Straight && c.Vertical) { double dx = c.End.X - c.Start.X, dy = c.End.Y - c.Start.Y, w = Math.Abs(dy), h = Math.Abs(dx); var m = c.Center; xf = $"<a:xfrm rot=\"5400000\"{(dy < 0 ? " flipH=\"1\"" : "")}{(dx > 0 ? " flipV=\"1\"" : "")}><a:off x=\"{E(m.X - w / 2)}\" y=\"{E(m.Y - h / 2)}\"/><a:ext cx=\"{E(w)}\" cy=\"{E(h)}\"/></a:xfrm>"; } else xf = Xfrm(c);
            string Cx(string t, string? eid, int site) => eid != null && _ids.TryGetValue(eid, out var n) ? $"<a:{t} id=\"{n}\" idx=\"{site}\"/>" : "";
            return $"<p:cxnSp><p:nvCxnSpPr>{Nv(c, id, morph)}<p:cNvCxnSpPr>{Cx("stCxn", c.StartId, c.StartSite)}{Cx("endCxn", c.EndId, c.EndSite)}</p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr>{xf}{(c.Kind == ConnectorKind.Straight ? Prst(geo, null) : $"<a:prstGeom prst=\"{geo}\"><a:avLst><a:gd name=\"adj1\" fmla=\"val {(int)(c.Bend * 100000)}\"/></a:avLst></a:prstGeom>")}{Line(c.Stroke, op, End(c.StartHead, "headEnd") + End(c.EndHead, "tailEnd"))}{Shadow(c.Shadow, op)}</p:spPr></p:cxnSp>";
        }
        string Image(ImageElement i, double op, bool morph, int id)
        {
            var a = x._d.FindMedia(i.MediaId); if (a == null) return ""; var rid = x.AddImage(part, a, out var svg); if (rid == null) return ""; int P(double v) => (int)Math.Round(v * 100000); var eff = (op < .999 ? $"<a:alphaModFix amt=\"{(int)(op * 100000)}\"/>" : "") + (i.Grayscale ? "<a:grayscl/>" : "") + (i.Brightness != 0 ? $"<a:lum bright=\"{(int)(i.Brightness * 1000)}\"/>" : "");
            var ext = svg == null ? "" : $"<a:extLst><a:ext uri=\"{{96DAC541-7B7A-43D3-8B79-37D633B846F1}}\"><asvg:svgBlip xmlns:asvg=\"http://schemas.microsoft.com/office/drawing/2016/SVG/main\" r:embed=\"{svg}\"/></a:ext></a:extLst>";
            return $"<p:pic><p:nvPicPr>{Nv(i, id, morph)}<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"{(i.Locked ? " noMove=\"1\"" : "")}/></p:cNvPicPr><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"{rid}\">{eff}{ext}</a:blip><a:srcRect l=\"{P(i.CropL)}\" t=\"{P(i.CropT)}\" r=\"{P(i.CropR)}\" b=\"{P(i.CropB)}\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>{Xfrm(i)}{Prst(i.Mask, i.MaskAdjust)}{Line(i.Stroke, op)}{Shadow(i.Shadow, op)}</p:spPr></p:pic>";
        }
        string Table(TableElement t, double op, bool morph, int id)
        {
            x._rep.Tables++; if (t.Rotation != 0) x._rep.Warn($"Slayt {index + 1}: PowerPoint tabloları döndürülemez, tablo düz yazıldı."); var sb = new StringBuilder(); var th = x._d.Theme;
            sb.Append($"<p:graphicFrame><p:nvGraphicFramePr>{Nv(t, id, morph)}<p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"{E(t.X)}\" y=\"{E(t.Y)}\"/><a:ext cx=\"{E(t.W)}\" cy=\"{E(t.H)}\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr{(t.HeaderRow ? " firstRow=\"1\"" : "")}{(t.FirstColumn ? " firstCol=\"1\"" : "")}{(t.Banded ? " bandRow=\"1\"" : "")}><a:tableStyleId>{{2D5ABB26-0587-4C30-8999-92F81FD0307C}}</a:tableStyleId></a:tblPr><a:tblGrid>{string.Concat(t.ColWidths.Select(w => $"<a:gridCol w=\"{E(w)}\"/>"))}</a:tblGrid>");
            for (int r = 0; r < t.Rows; r++)
            {
                sb.Append($"<a:tr h=\"{E(t.RowHeights[r])}\">");
                for (int c = 0; c < t.Cols; c++)
                {
                    var cell = t.Cells[r][c]; var (or, oc) = Owner(t, r, c); string at = ""; if (cell.Merged) { if (oc < c) at += " hMerge=\"1\""; if (or < r) at += " vMerge=\"1\""; if (r == or && t.Cells[or][oc].RowSpan > 1) at = $" rowSpan=\"{t.Cells[or][oc].RowSpan}\"" + at; if (c == oc && t.Cells[or][oc].ColSpan > 1) at = $" gridSpan=\"{t.Cells[or][oc].ColSpan}\"" + at; } else { if (cell.RowSpan > 1) at += $" rowSpan=\"{cell.RowSpan}\""; if (cell.ColSpan > 1) at += $" gridSpan=\"{cell.ColSpan}\""; }
                    var look = TableStyles.Resolve(t, or, oc, th); var tx = cell.Merged ? cell.Text : TableStyles.StyledText(cell, look); if (!cell.Text.IsEmpty) x._rep.Texts++;
                    string B(Stroke? s, string tag) => s == null ? $"<a:{tag} w=\"0\"><a:noFill/></a:{tag}>" : Line(s, op, tag: "a:" + tag); var b = look.Border;
                    // komşu hücrelerin ortak kenarı iki tarafta da yazılır
                    var up = b.T ?? (or > 0 ? TableStyles.Resolve(t, Owner(t, or - 1, oc).Item1, Owner(t, or - 1, oc).Item2, th).Border.B : null); var lf = b.L ?? (oc > 0 ? TableStyles.Resolve(t, Owner(t, or, oc - 1).Item1, Owner(t, or, oc - 1).Item2, th).Border.R : null);
                    sb.Append($"<a:tc{at}><a:txBody><a:bodyPr/><a:lstStyle/>{Paragraphs(tx, _lang, op, Link)}</a:txBody><a:tcPr{(tx.VertRotation == 0 ? "" : tx.VertRotation == 90 ? " vert=\"vert\"" : " vert=\"vert270\"")} marL=\"{E(tx.InsetL)}\" marR=\"{E(tx.InsetR)}\" marT=\"{E(tx.InsetT)}\" marB=\"{E(tx.InsetB)}\" anchor=\"{tx.Anchor switch { VAlign.Middle => "ctr", VAlign.Bottom => "b", _ => "t" }}\">{B(lf, "lnL")}{B(b.R, "lnR")}{B(up, "lnT")}{B(b.B, "lnB")}{FillXml(look.Fill, op, 1, 1)}</a:tcPr></a:tc>");
                }
                sb.Append("</a:tr>");
            }
            return sb.Append("</a:tbl></a:graphicData></a:graphic></p:graphicFrame>").ToString();
        }
        static (int, int) Owner(TableElement t, int r, int c)
        {
            if (!t.Cells[r][c].Merged) return (r, c); for (int i = r; i >= 0; i--) for (int j = c; j >= 0; j--) { var m = t.Cells[i][j]; if (!m.Merged && i + m.RowSpan > r && j + m.ColSpan > c) return (i, j); } return (r, c);
        }
        string Chart(ChartElement c, double op, bool morph, int id)
        {
            x._rep.Charts++; if (op < .999) x._rep.Warn($"Slayt {index + 1}: grafik saydamlığı PowerPoint'e aktarılamaz."); if (c.Rotation != 0) x._rep.Warn($"Slayt {index + 1}: PowerPoint grafikleri döndürülemez, grafik düz yazıldı.");
            var cp = part.AddNewPart<ChartPart>(); var ep = cp.AddEmbeddedPackagePart(EmbeddedPackagePartType.Xlsx); using (var ms = new MemoryStream(ChartWriter.Workbook(c))) ep.FeedData(ms); Put(cp, ChartWriter.Xml(c, x._d.Theme, cp.GetIdOfPart(ep)));
            return $"<p:graphicFrame><p:nvGraphicFramePr>{Nv(c, id, morph)}<p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"{E(c.X)}\" y=\"{E(c.Y)}\"/><a:ext cx=\"{E(c.W)}\" cy=\"{E(c.H)}\"/></p:xfrm><a:graphic><a:graphicData uri=\"{NsC}\"><c:chart xmlns:c=\"{NsC}\" r:id=\"{part.GetIdOfPart(cp)}\"/></a:graphicData></a:graphic></p:graphicFrame>";
        }
        string Media(MediaElement m, double op, bool morph, int id)
        {
            var a = x._d.FindMedia(m.MediaId); var path = a == null ? null : x._img.Media.GetPath(a); if (a == null || path == null) { x._rep.Warn($"Slayt {index + 1}: eksik medya dosyası atlandı ({a?.FileName ?? "?"})."); return ""; }
            string ct = a.Ext switch { "mp4" or "m4v" => "video/mp4", "mov" => "video/quicktime", "wmv" => "video/x-ms-wmv", "avi" => "video/x-msvideo", "webm" => "video/webm", "mkv" => "video/x-matroska", "mpg" or "mpeg" => "video/mpeg", "mp3" => "audio/mpeg", "wav" => "audio/wav", "m4a" => "audio/mp4", "aac" => "audio/aac", "flac" => "audio/flac", "ogg" => "audio/ogg", "wma" => "audio/x-ms-wma", _ => m.IsVideo ? "video/mp4" : "audio/mpeg" };
            if (a.Ext is "flac" or "ogg" or "webm" or "mkv") x._rep.Warn($"Slayt {index + 1}: .{a.Ext} biçimi PowerPoint'in her sürümünde oynamayabilir. MP4 veya MP3 önerilir.");
            if (!x._mediaParts.TryGetValue(a.Id, out var mp)) { mp = ((PresentationDocument)part.OpenXmlPackage).CreateMediaDataPart(ct, "." + a.Ext); using var f = File.OpenRead(path); mp.FeedData(f); x._mediaParts[a.Id] = mp; } x._rep.Media++;
            string link = m.IsVideo ? part.AddVideoReferenceRelationship(mp).Id : part.AddAudioReferenceRelationship(mp).Id, med = part.AddMediaReferenceRelationship(mp).Id; string? poster = null; if (x._d.FindMedia(m.PosterId) is { } po) poster = x.AddImage(part, po, out _);
            if (poster == null) { using var pb = new SKBitmap(m.IsVideo ? 640 : 128, m.IsVideo ? Math.Max(1, (int)(640 * m.H / Math.Max(1, m.W))) : 128); using (var c = new SKCanvas(pb)) { c.Clear(SKColors.Transparent); c.Scale((float)(pb.Width / m.W), (float)(pb.Height / m.H)); var k = (MediaElement)Json.Clone<SlideElement>(m); k.X = k.Y = k.Rotation = 0; k.Opacity = 100; x._rr.DrawElement(c, k, SlideGenius.Core.Animation.AnimState.Default); } var ip = part.AddImagePart(ImagePartType.Png); using var en = pb.Encode(SKEncodedImageFormat.Png, 100); using var st = en.AsStream(); ip.FeedData(st); poster = part.GetIdOfPart(ip); }
            _media.Add((m, id)); var nv = Nv(m, id, morph).Replace("/>", "><a:hlinkClick r:id=\"\" action=\"ppaction://media\"/></p:cNvPr>");
            return $"<p:pic><p:nvPicPr>{nv}<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr><a:{(m.IsVideo ? "video" : "audio")}File r:link=\"{link}\"/><p:extLst><p:ext uri=\"{{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}}\"><p14:media xmlns:p14=\"{NsP14}\" r:embed=\"{med}\"/></p:ext></p:extLst></p:nvPr></p:nvPicPr><p:blipFill><a:blip r:embed=\"{poster}\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>{Xfrm(m)}<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
        }
    }
}
