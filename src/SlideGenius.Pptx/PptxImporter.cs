using System.Globalization;
using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using SkiaSharp;
using SlideGenius.Core.Model;
using SlideGenius.Rendering;

namespace SlideGenius.Pptx;

public enum ImportSeverity { Info, Partial, Lost }
public sealed record ImportNote(ImportSeverity Severity, int Slide, string Message);
public sealed class ImportReport
{
    public List<ImportNote> Notes { get; } = [];
    public int Slides, Texts, Shapes, Images, Tables, Charts, Media, Animations;
    public void Add(ImportSeverity s, int slide, string m) { if (!Notes.Any(n => n.Slide == slide && n.Message == m)) Notes.Add(new(s, slide, m)); }
    /// <summary>Yaklaşık uyumluluk yüzdesi.</summary>
    public int Score { get { int total = Texts + Shapes + Images + Tables + Charts + Media + Animations + 1, bad = Notes.Count(n => n.Severity == ImportSeverity.Lost) * 2 + Notes.Count(n => n.Severity == ImportSeverity.Partial); return Math.Clamp((int)Math.Round(100 - bad * 60.0 / (total + bad)), 30, 100); } }
}
public sealed class PptxImportException(string message, Exception? inner = null) : Exception(message, inner);
/// <summary>İçe aktarılan medyayı proje deposuna ekler.</summary>
public interface IMediaSink { MediaAsset Add(Stream data, string fileName, MediaKind kind); MediaAsset AddLink(string path, MediaKind kind); }

/// <summary>PPTX dosyasını düzenlenebilir SlideGenius sunumuna çevirir ve kayıpları raporlar.</summary>
public sealed class PptxImporter
{
    readonly IMediaSink _sink; readonly Presentation _d = new(); readonly ImportReport _rep = new(); readonly Dictionary<Uri, MediaAsset?> _media = []; XElement? _tableStyles;
    /// <summary>EMF/WMF gibi biçimleri PNG'ye çeviren isteğe bağlı dönüştürücü.</summary>
    public static Func<byte[], byte[]?>? MetafileConverter { get; set; }
    PptxImporter(IMediaSink s) => _sink = s;

    public static (Presentation Doc, ImportReport Report) Import(string path, IMediaSink sink, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var head = new byte[8]; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { if (f.Length < 100) throw new PptxImportException("Dosya boş veya çok kısa; geçerli bir PowerPoint dosyası değil."); f.ReadExactly(head); }
        if (head[0] == 0xD0 && head[1] == 0xCF) throw new PptxImportException("Bu dosya parola korumalı ya da eski PPT biçiminde. PowerPoint'te açıp parolasız .pptx olarak kaydedin.");
        if (head[0] != 'P' || head[1] != 'K') throw new PptxImportException("Dosya bozuk ya da PowerPoint (.pptx) biçiminde değil.");
        var x = new PptxImporter(sink);
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var doc = PresentationDocument.Open(fs, false, new OpenSettings { AutoSave = false, MaxCharactersInPart = 200_000_000 });
            x.Run(doc, progress, ct); x._d.Title = !string.IsNullOrWhiteSpace(doc.PackageProperties.Title) && doc.PackageProperties.Title is not ("PowerPoint Presentation" or "PowerPoint Sunusu") ? doc.PackageProperties.Title! : Path.GetFileNameWithoutExtension(path); x._d.Author = doc.PackageProperties.Creator ?? "";
        }
        catch (OperationCanceledException) { throw; }
        catch (PptxImportException) { throw; }
        catch (Exception e) { throw new PptxImportException("Dosya bozuk veya okunamıyor. Ayrıntı: " + e.Message, e); }
        return (x._d, x._rep);
    }

    // ---- XML yardımcıları ----
    static readonly XNamespace A = Dml.NsA, P = Dml.NsP, R = Dml.NsR;
    static XElement Root(OpenXmlPart p) { using var s = p.GetStream(FileMode.Open, FileAccess.Read); return XDocument.Load(s).Root!; }
    static XElement? El(XElement? e, params string[] path) { foreach (var n in path) e = e?.Elements().FirstOrDefault(x => x.Name.LocalName == n); return e; }
    static IEnumerable<XElement> Els(XElement? e, string n) => e?.Elements().Where(x => x.Name.LocalName == n) ?? [];
    static string? At(XElement? e, string n) => (string?)e?.Attribute(n);
    static double Num(string? s, double d = 0) => s == null ? d : s.EndsWith('%') ? double.TryParse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var q) ? q * 1000 : d : double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : d;
    static double Emu(string? s, double d = 0) => s == null ? d * 1 : Num(s) / 12700;
    static bool Bool(string? s, bool d = false) => s == null ? d : s is "1" or "true" or "on";

    sealed class Scope { public required OpenXmlPart Part; public required Dictionary<string, string> Map; public XElement? Layout, Master; public int Slide; public bool Inherited; }
    Dictionary<string, string> _slotOf = [];   // dk1,lt1.. -> tema yuvası
    XElement? _themeXml, _mainThemeXml; Uri? _mainMaster; Dictionary<string, string> _mainSlots = [];
    /// <summary>Başka ana slayt kullanan slaytta renkler ve yazı tipleri o temanın gerçek değerleriyle alınır.</summary>
    void UseThemeOf(SlideMasterPart? m)
    {
        if (m == null || m.Uri == _mainMaster || m.ThemePart == null) { _themeXml = _mainThemeXml; _slotOf = _mainSlots; _altFonts = null; return; }
        _themeXml = Root(m.ThemePart); _slotOf = []; var fs = El(_themeXml, "themeElements", "fontScheme"); _altFonts = (At(El(fs, "majorFont", "latin"), "typeface") ?? "Inter", At(El(fs, "minorFont", "latin"), "typeface") ?? "Inter");
    }
    (string H, string B)? _altFonts;
    ColorRef Tx => _slotOf.Count > 0 ? "text" : new ColorRef(null, uint.TryParse(ThemeHex("dk1"), NumberStyles.HexNumber, null, out var v) ? v : 0, 0, 100);
    string ThemeHex(string k) { var c = El(_themeXml, "themeElements", "clrScheme", k)?.Elements().FirstOrDefault(); return At(c, "lastClr") ?? At(c, "val") ?? "000000"; }

    void Run(PresentationDocument doc, IProgress<double>? progress, CancellationToken ct)
    {
        var pp = doc.PresentationPart ?? throw new PptxImportException("Dosyada sunum içeriği bulunamadı."); var pres = Root(pp); var sz = El(pres, "sldSz"); if (sz != null) { _d.Width = Math.Clamp(Emu(At(sz, "cx"), 960), 72, 4032); _d.Height = Math.Clamp(Emu(At(sz, "cy"), 540), 72, 4032); }
        if (pp.TableStylesPart != null) try { _tableStyles = Root(pp.TableStylesPart); } catch { }
        var ids = Els(El(pres, "sldIdLst"), "sldId").ToList(); SlideMasterPart? firstMaster = null; if (ids.Count > 0 && (string?)ids[0].Attribute(R + "id") is { } r0 && pp.TryGetPartById(r0, out var p0)) firstMaster = (p0 as SlidePart)?.SlideLayoutPart?.SlideMasterPart; firstMaster ??= pp.SlideMasterParts.FirstOrDefault(); if (firstMaster != null) ReadTheme(firstMaster); _mainMaster = firstMaster?.Uri; _mainThemeXml = _themeXml; _mainSlots = _slotOf;
        var idToSlide = new Dictionary<string, Slide>(); int n = 0;
        foreach (var sid in ids)
        {
            ct.ThrowIfCancellationRequested(); n++; var rid = (string?)sid.Attribute(R + "id"); if (rid == null || !pp.TryGetPartById(rid, out var part) || part is not SlidePart sp) { _rep.Add(ImportSeverity.Lost, n, "Slayt parçası dosyada bulunamadı."); continue; }
            Slide s; try { s = ReadSlide(sp, n); } catch (Exception e) when (e is not OperationCanceledException) { _rep.Add(ImportSeverity.Lost, n, "Slayt okunamadı: " + e.Message); s = new Slide(); }
            _d.Slides.Add(s); idToSlide[At(sid, "id") ?? ""] = s; progress?.Report(n / (double)ids.Count);
        }
        foreach (var sec in pres.Descendants().Where(e => e.Name.LocalName == "section")) { var f = sec.Descendants().FirstOrDefault(e => e.Name.LocalName == "sldId"); if (f != null && idToSlide.TryGetValue(At(f, "id") ?? "", out var s)) s.SectionStart = At(sec, "name") ?? "Bölüm"; }
        if (_d.Slides.Count == 0) throw new PptxImportException("Dosyada slayt yok."); _rep.Slides = _d.Slides.Count; _d.Settings.Loop = Bool(At(pp.PresentationPropertiesPart is { } prp ? El(Root(prp), "showPr") : null, "loop"));
        foreach (var f in _d.Slides.SelectMany(s => s.Elements).SelectMany(e => e.TextBodies()).SelectMany(b => b.Paragraphs).SelectMany(p => p.Runs).Select(r => _d.Theme.ResolveFont(r.Style.Font)).Distinct().Where(f => !FontService.Default.IsAvailable(f)).Take(12)) _rep.Add(ImportSeverity.Info, 0, $"\"{f}\" yazı tipi bu bilgisayarda yok; benzeri gösterilir, adı korunur.");
        if (doc.PresentationPart!.SlideParts.Any(p => p.SlideCommentsPart != null || p.commentParts.Any())) _rep.Add(ImportSeverity.Lost, 0, "Yorumlar alınmadı."); if (doc.PresentationPart!.VbaProjectPart != null) _rep.Add(ImportSeverity.Lost, 0, "Makrolar güvenlik nedeniyle alınmadı.");
    }

    void ReadTheme(SlideMasterPart m)
    {
        var t = _d.Theme; t.Id = "pptx"; t.Name = "İçe aktarılan"; if (m.ThemePart == null) return; _themeXml = Root(m.ThemePart); var el = El(_themeXml, "themeElements"); var cs = El(el, "clrScheme"); t.Name = At(cs, "name") ?? t.Name; var map = ClrMap(Root(m));
        string Hex(string k) { var c = El(cs, k)?.Elements().FirstOrDefault(); return "#" + (At(c, "lastClr") ?? (c?.Name.LocalName == "srgbClr" ? At(c, "val") : null) ?? "000000"); }
        t.Bg = Hex(map["bg1"]); t.Text = Hex(map["tx1"]); t.Bg2 = Hex(map["bg2"]); t.Text2 = Hex(map["tx2"]); for (int i = 0; i < 6; i++) t.Accents[i] = Hex(map["accent" + (i + 1)]); t.Link = Hex(map["hlink"]);
        _slotOf = new() { [map["bg1"]] = "bg", [map["tx1"]] = "text", [map["bg2"]] = "bg2", [map["tx2"]] = "text2", [map["hlink"]] = "link" }; for (int i = 1; i <= 6; i++) _slotOf[map["accent" + i]] = "accent" + i;
        t.HeadingFont = At(El(el, "fontScheme", "majorFont", "latin"), "typeface") is { Length: > 0 } h ? h : "Inter"; t.BodyFont = At(El(el, "fontScheme", "minorFont", "latin"), "typeface") is { Length: > 0 } b ? b : "Inter"; t.TitleBold = false;
    }
    static Dictionary<string, string> ClrMap(XElement master)
    {
        var d = new Dictionary<string, string> { ["bg1"] = "lt1", ["tx1"] = "dk1", ["bg2"] = "lt2", ["tx2"] = "dk2", ["hlink"] = "hlink", ["folHlink"] = "folHlink" }; for (int i = 1; i <= 6; i++) d["accent" + i] = "accent" + i; var m = El(master, "clrMap"); if (m != null) foreach (var a in m.Attributes()) d[a.Name.LocalName] = a.Value; return d;
    }

    Slide ReadSlide(SlidePart sp, int n)
    {
        var x = Root(sp); var lp = sp.SlideLayoutPart; var mp = lp?.SlideMasterPart; var layout = lp != null ? Root(lp) : null; var master = mp != null ? Root(mp) : null; UseThemeOf(mp); var map = master != null ? ClrMap(master) : ClrMap(new XElement("x")); foreach (var a in El(x, "clrMapOvr", "overrideClrMapping")?.Attributes() ?? []) map[a.Name.LocalName] = a.Value;
        var s = new Slide { Hidden = !Bool(At(x, "show"), true) }; var sc = new Scope { Part = sp, Map = map, Layout = layout, Master = master, Slide = n }; var spidMap = new Dictionary<string, SlideElement>();
        // arka plan: slayt > düzen > ana slayt
        s.Background = Background(El(x, "cSld", "bg"), sc) ?? (lp != null ? Background(El(layout, "cSld", "bg"), With(sc, lp)) : null) ?? (mp != null ? Background(El(master, "cSld", "bg"), With(sc, mp)) : null) ?? Fill.Solid(_slotOf.Count > 0 ? "bg" : "#FFFFFF");
        // ana slayt ve düzen süslemeleri kilitli nesne olarak gelir
        bool showL = Bool(At(x, "showMasterSp"), true), showM = showL && Bool(At(layout, "showMasterSp"), true); if (showM && mp != null) Decor(master!, With(sc, mp)); if (showL && lp != null) Decor(layout!, With(sc, lp));
        void Decor(XElement root, Scope q) { foreach (var e in Children(El(root, "cSld", "spTree"))) if (Ph(e) == null) foreach (var el in Read(e, q, null)) { el.Locked = true; el.Name = "Ana slayt öğesi"; s.Elements.Add(el); } }
        foreach (var e in Children(El(x, "cSld", "spTree"))) foreach (var el in Read(e, sc, spidMap)) s.Elements.Add(el);
        // bağlantı kimlikleri
        foreach (var c in s.AllElements().OfType<ConnectorElement>()) { c.StartId = c.StartId != null && spidMap.TryGetValue(c.StartId, out var a) ? a.Id : null; c.EndId = c.EndId != null && spidMap.TryGetValue(c.EndId, out var b) ? b.Id : null; }
        if (sp.NotesSlidePart is { } np) { var nx = Root(np); var body = nx.Descendants(P + "sp").FirstOrDefault(e => At(Ph(e), "type") == "body") ?? nx.Descendants(P + "sp").FirstOrDefault(e => Ph(e) != null && At(Ph(e), "type") is null or "body" && El(e, "txBody") != null && At(Ph(e), "type") != "sldNum"); if (body != null) s.Notes = string.Join("\n", body.Descendants(A + "p").Select(p => string.Concat(p.Descendants().Where(t => t.Name.LocalName is "t" or "br").Select(t => t.Name.LocalName == "br" ? "\n" : t.Value)))).Trim(); }
        ReadTransition(x, s, n); ReadTiming(x, s, n, spidMap); return s;
    }
    static Scope With(Scope s, OpenXmlPart p) => new() { Part = p, Map = s.Map, Layout = p is SlideLayoutPart ? null : s.Layout, Master = p is SlideMasterPart ? null : s.Master, Slide = s.Slide, Inherited = true };
    static IEnumerable<XElement> Children(XElement? tree)
    {
        foreach (var e in tree?.Elements() ?? [])
            if (e.Name.LocalName == "AlternateContent") { var pick = El(e, "Fallback") is { } fb && fb.HasElements ? fb : El(e, "Choice"); foreach (var c in pick?.Elements() ?? []) yield return c; }
            else if (e.Name.LocalName is not ("nvGrpSpPr" or "grpSpPr" or "extLst")) yield return e;
    }
    static XElement? Ph(XElement? e) => e?.Elements().Where(x => x.Name.LocalName.StartsWith("nv")).SelectMany(x => x.Elements()).Where(x => x.Name.LocalName == "nvPr").Elements().FirstOrDefault(x => x.Name.LocalName == "ph");
    static XElement? CNvPr(XElement e) => e.Elements().Where(x => x.Name.LocalName.StartsWith("nv")).Elements().FirstOrDefault(x => x.Name.LocalName == "cNvPr");

    XElement? FindPh(XElement? root, XElement ph, bool master)
    {
        if (root == null) return null; string type = At(ph, "type") ?? "body", idx = At(ph, "idx") ?? "0"; var all = Children(El(root, "cSld", "spTree")).Where(e => Ph(e) != null).ToList();
        static string Norm(string t) => t switch { "ctrTitle" => "title", "subTitle" => "body", "obj" => "body", _ => t }; if (!master) { var m = all.FirstOrDefault(e => (At(Ph(e), "idx") ?? "0") == idx && (idx != "0" || Norm(At(Ph(e), "type") ?? "body") == Norm(type))); if (m != null) return m; }
        return all.FirstOrDefault(e => Norm(At(Ph(e), "type") ?? "body") == Norm(type)) ?? (type is "obj" or "body" or "tbl" or "chart" or "pic" ? all.FirstOrDefault(e => (At(Ph(e), "type") ?? "body") == "body") : null);
    }

    // ---- renk ve dolgu ----
    ColorRef? Color(XElement? holder, Scope sc, ColorRef? ph = null)
    {
        var c = holder?.Elements().FirstOrDefault(e => e.Name.LocalName is "srgbClr" or "schemeClr" or "sysClr" or "prstClr" or "scrgbClr" or "hslClr"); if (c == null) return null; string? slot = null; uint rgb = 0; string v = At(c, "val") ?? "";
        switch (c.Name.LocalName)
        {
            case "srgbClr": uint.TryParse(v, NumberStyles.HexNumber, null, out rgb); break; case "sysClr": uint.TryParse(At(c, "lastClr") ?? (v == "window" ? "FFFFFF" : "000000"), NumberStyles.HexNumber, null, out rgb); break;
            case "schemeClr": if (v == "phClr") { if (ph is not { } p) return null; slot = p.Slot; rgb = p.Rgb; if (p.Tint != 0) { rgb = p.Resolve(_d.Theme) & 0xFFFFFF; slot = null; } } else { var k = sc.Map.GetValueOrDefault(v, v); if (_slotOf.TryGetValue(k, out var sl)) slot = sl; else uint.TryParse(ThemeHex(k), NumberStyles.HexNumber, null, out rgb); } break;
            case "scrgbClr": { uint F(string n) { double l = Num(At(c, n)) / 100000; l = l <= .0031308 ? 12.92 * l : 1.055 * Math.Pow(l, 1 / 2.4) - .055; return (uint)Math.Clamp(Math.Round(l * 255), 0, 255); } rgb = F("r") << 16 | F("g") << 8 | F("b"); break; }
            case "hslClr": rgb = ColorMath.FromHsl(Num(At(c, "hue")) / 21600000, Num(At(c, "sat")) / 100000, Num(At(c, "lum")) / 100000); break; default: rgb = SKColor.TryParse(Named(v), out var nk) ? (uint)nk & 0xFFFFFF : 0; break;
        }
        double alpha = 100; var mods = c.Elements().ToList(); double lm = 100, lo = 0; bool other = false; foreach (var m in mods) { double q = Num(At(m, "val")) / 1000; switch (m.Name.LocalName) { case "alpha": alpha = q; break; case "lumMod": lm = lm * q / 100; lo = lo * q / 100; break; case "lumOff": lo += q; break; case "extLst": break; default: other = true; break; } }
        int al = (int)Math.Round(Math.Clamp(alpha, 0, 100)); if (!other) { if (lm >= 99.9 && lo < .1) return new(slot, rgb, 0, al); if (slot != null && Math.Abs(lm + lo - 100) < 1.5) return new(slot, 0, (int)Math.Round(lo), al); if (slot != null && lo < .1 && lm < 100) return new(slot, 0, -(int)Math.Round(100 - lm), al); }
        uint b = slot != null ? _d.Theme.GetSlot(slot) : rgb;
        foreach (var m in mods)
        {
            double q = Num(At(m, "val")) / 100000; ColorMath.ToHsl(b, out var h, out var s, out var l);
            switch (m.Name.LocalName)
            {
                case "lumMod": b = ColorMath.FromHsl(h, s, Math.Clamp(l * q, 0, 1)); break; case "lumOff": b = ColorMath.FromHsl(h, s, Math.Clamp(l + q, 0, 1)); break; case "satMod": b = ColorMath.FromHsl(h, Math.Clamp(s * q, 0, 1), l); break; case "satOff": b = ColorMath.FromHsl(h, Math.Clamp(s + q, 0, 1), l); break; case "hueOff": b = ColorMath.FromHsl(((h + Num(At(m, "val")) / 21600000) % 1 + 1) % 1, s, l); break;
                case "tint": b = Lin(b, 1, q); break; case "shade": b = Lin(b, 0, q); break; case "gray": b = ColorMath.FromHsl(h, 0, l); break; case "inv": b = ~b & 0xFFFFFF; break; case "comp": b = ColorMath.FromHsl((h + .5) % 1, s, l); break;
            }
        }
        return new(null, b, 0, al);
        static uint Lin(uint c, double to, double q) { uint F(int s) { double v = ((c >> s) & 255) / 255.0, l = v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); l = to + (l - to) * q; l = l <= .0031308 ? 12.92 * l : 1.055 * Math.Pow(l, 1 / 2.4) - .055; return (uint)Math.Clamp(Math.Round(l * 255), 0, 255); } return F(16) << 16 | F(8) << 8 | F(0); }
        static string Named(string v) => v.ToLowerInvariant() switch { "black" => "#000000", "white" => "#FFFFFF", "red" => "#FF0000", "green" => "#008000", "blue" => "#0000FF", "yellow" => "#FFFF00", "gray" or "grey" => "#808080", "orange" => "#FFA500", "ltgray" or "lightgray" => "#D3D3D3", "dkgray" or "darkgray" => "#A9A9A9", "navy" => "#000080", "purple" => "#800080", "cyan" => "#00FFFF", "magenta" => "#FF00FF", _ => "#808080" };
    }
    Fill? ReadFill(XElement? pr, Scope sc, ColorRef? ph = null)
    {
        foreach (var f in pr?.Elements() ?? [])
            switch (f.Name.LocalName)
            {
                case "noFill": return Fill.None; case "solidFill": return Color(f, sc, ph) is { } c ? Fill.Solid(c) : null;
                case "gradFill": { var st = Els(El(f, "gsLst"), "gs").Select(g => (C: Color(g, sc, ph), P: Num(At(g, "pos")) / 100000)).Where(g => g.C != null).Select(g => new GradientStop(g.C!.Value, g.P)).ToList(); if (st.Count == 0) return null; if (st.Count == 1) return Fill.Solid(st[0].Color); return new() { Kind = FillKind.Gradient, Stops = st, Color = st[0].Color, Angle = Num(At(El(f, "lin"), "ang")) / 60000, Radial = El(f, "path") != null }; }
                case "blipFill": { var a = Blip(El(f, "blip"), sc, out int al); if (a == null) return null; if (El(f, "tile") != null) _rep.Add(ImportSeverity.Partial, sc.Slide, "Döşenen görsel dolgu, alanı kaplayan tek görsel olarak alındı."); return Fill.Image(a.Id, al); }
                case "pattFill": _rep.Add(ImportSeverity.Partial, sc.Slide, "Desen dolgu düz renge çevrildi."); return Color(El(f, "fgClr"), sc, ph) is { } pc ? Fill.Solid(pc with { Tint = pc.Slot != null ? 40 : 0 }) : null; case "grpFill": return null;
            }
        return null;
    }
    Fill? Background(XElement? bg, Scope sc)
    {
        if (bg == null) return null; if (El(bg, "bgPr") is { } p) return ReadFill(p, sc); if (El(bg, "bgRef") is { } r) { var c = Color(r, sc); int idx = (int)Num(At(r, "idx")); var st = idx >= 1001 ? El(_themeXml, "themeElements", "fmtScheme", "bgFillStyleLst")?.Elements().ElementAtOrDefault(idx - 1001) : null; if (st != null && st.Name.LocalName == "gradFill" && ReadFill(new XElement("x", st), sc, c) is { } g) return g; return c is { } k ? Fill.Solid(k) : null; }
        return null;
    }
    Stroke? ReadStroke(XElement? ln, Scope sc, Stroke? inherit)
    {
        if (ln == null) return inherit; if (El(ln, "noFill") != null) return new(ColorRef.Transparent, 0); var c = Color(El(ln, "solidFill"), sc) ?? (El(ln, "gradFill") is { } g ? Color(Els(El(g, "gsLst"), "gs").FirstOrDefault(), sc) : null) ?? inherit?.Color; if (c == null) return inherit; var s = new Stroke(c.Value, At(ln, "w") is { } w ? Emu(w) : inherit?.Width ?? .75);
        s.Dash = At(El(ln, "prstDash"), "val") switch { "dash" or "sysDash" => DashKind.Dash, "dot" or "sysDot" => DashKind.Dot, "dashDot" or "sysDashDot" or "lgDashDot" or "lgDashDotDot" => DashKind.DashDot, "lgDash" => DashKind.LongDash, null => inherit?.Dash ?? DashKind.Solid, _ => DashKind.Solid }; return s;
    }
    static Stroke? Vis(Stroke? s) => s is { Width: > 0, Color.Alpha: > 0 } ? s : null;
    Shadow? ReadShadow(XElement? pr, Scope sc)
    {
        var ef = El(pr, "effectLst"); if (ef == null) return null; foreach (var o in ef.Elements().Where(e => e.Name.LocalName is not "outerShdw")) _rep.Add(ImportSeverity.Partial, sc.Slide, o.Name.LocalName switch { "glow" => "Işıma efekti alınmadı.", "reflection" => "Yansıma efekti alınmadı.", "innerShdw" => "İç gölge alınmadı.", "softEdge" => "Yumuşak kenar alınmadı.", _ => "Bir görsel efekt alınmadı." });
        return El(ef, "outerShdw") is { } s ? new Shadow { Color = Color(s, sc) ?? "#000000@40", Blur = Emu(At(s, "blurRad")), Distance = Emu(At(s, "dist")), Angle = Num(At(s, "dir")) / 60000 } : null;
    }

    // ---- medya ----
    MediaAsset? Blip(XElement? blip, Scope sc, out int alpha)
    {
        alpha = 100; if (blip == null) return null; if (El(blip, "alphaModFix") is { } am) alpha = (int)(Num(At(am, "amt"), 100000) / 1000); var svg = blip.Descendants().FirstOrDefault(e => e.Name.LocalName == "svgBlip"); if (svg != null && (string?)svg.Attribute(R + "embed") is { } sv && Embedded(sv, sc, MediaKind.Image) is { } a) return a;
        if ((string?)blip.Attribute(R + "embed") is { Length: > 0 } id) return Embedded(id, sc, MediaKind.Image); if ((string?)blip.Attribute(R + "link") is { Length: > 0 }) _rep.Add(ImportSeverity.Lost, sc.Slide, "Dosyaya gömülmemiş, dış bağlantılı görsel alınmadı."); return null;
    }
    MediaAsset? Embedded(string rid, Scope sc, MediaKind kind)
    {
        if (!sc.Part.TryGetPartById(rid, out var p)) { _rep.Add(ImportSeverity.Lost, sc.Slide, "Görsel dosyada bulunamadı."); return null; } if (_media.TryGetValue(p.Uri, out var ex)) return ex; var name = Path.GetFileName(p.Uri.ToString()); var ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant(); using var s = p.GetStream(FileMode.Open, FileAccess.Read); MediaAsset? a = null;
        if (ext is "emf" or "wmf" or "emz" or "wmz") { using var ms = new MemoryStream(); s.CopyTo(ms); var png = MetafileConverter?.Invoke(ms.ToArray()); if (png != null) { using var q = new MemoryStream(png); a = _sink.Add(q, Path.ChangeExtension(name, "png"), MediaKind.Image); _rep.Add(ImportSeverity.Partial, sc.Slide, $"{ext.ToUpperInvariant()} çizimi PNG görsele çevrildi."); } else _rep.Add(ImportSeverity.Lost, sc.Slide, $"{ext.ToUpperInvariant()} biçimindeki görsel gösterilemiyor."); }
        else a = _sink.Add(s, name, kind); return _media[p.Uri] = a;
    }

    // ---- nesneler ----
    IEnumerable<SlideElement> Read(XElement e, Scope sc, Dictionary<string, SlideElement>? ids)
    {
        List<SlideElement> l = []; try { if (ReadOne(e, sc, ids) is { } x) l.Add(x); } catch (Exception ex) when (ex is not OperationCanceledException) { if (Environment.GetEnvironmentVariable("SG_DEBUG") != null) Console.Error.WriteLine(ex); _rep.Add(ImportSeverity.Lost, sc.Slide, $"\"{At(CNvPr(e), "name")}\" nesnesi okunamadı."); }
        foreach (var x in l) { var c = CNvPr(e); x.Name = At(c, "name") ?? ""; x.AltText = At(c, "descr"); if (Bool(At(c, "hidden"))) x.Hidden = true; if (x.Name.StartsWith("!!")) { x.MorphKey = x.Name[2..]; x.Name = x.KindName; } if (ids != null && At(c, "id") is { } id) ids[id] = x; } return l;
    }
    static void Xfrm(XElement? x, SlideElement e)
    {
        if (x == null) return; e.X = Emu(At(El(x, "off"), "x")); e.Y = Emu(At(El(x, "off"), "y")); e.W = Emu(At(El(x, "ext"), "cx")); e.H = Emu(At(El(x, "ext"), "cy")); e.Rotation = ElementOps.Norm(Num(At(x, "rot")) / 60000); e.FlipH = Bool(At(x, "flipH")); e.FlipV = Bool(At(x, "flipV"));
    }
    SlideElement? ReadOne(XElement e, Scope sc, Dictionary<string, SlideElement>? ids)
    {
        switch (e.Name.LocalName)
        {
            case "sp": return Shape(e, sc); case "pic": return Picture(e, sc); case "cxnSp": return Connector(e, sc); case "graphicFrame": return Frame(e, sc);
            case "grpSp":
                {
                    var g = new GroupElement(); var x = El(e, "grpSpPr", "xfrm"); Xfrm(x, g); foreach (var c in Children(e)) g.Children.AddRange(Read(c, sc, ids)); if (g.Children.Count == 0) return null;
                    double cx = Emu(At(El(x, "chOff"), "x")), cy = Emu(At(El(x, "chOff"), "y")), cw = Emu(At(El(x, "chExt"), "cx")), ch = Emu(At(El(x, "chExt"), "cy")); if (x == null || cw <= 0 && ch <= 0) { g.FitToChildren(); return g; } double kx = cw > 0 ? g.W / cw : 1, ky = ch > 0 ? g.H / ch : 1;
                    foreach (var c in g.Children) { if (c.Rotation % 180 is > 45 and < 135 && Math.Abs(kx - ky) > .001) { var m = c.Center; double w = c.W * ky, h = c.H * kx; c.SetBounds(new(g.X + (m.X - cx) * kx - w / 2, g.Y + (m.Y - cy) * ky - h / 2, w, h)); } else c.SetBounds(new(g.X + (c.X - cx) * kx, g.Y + (c.Y - cy) * ky, c.W * kx, c.H * ky)); if (Bool(At(x, "flipH"))) { c.X = 2 * g.Center.X - c.X - c.W; c.FlipH = !c.FlipH; } if (Bool(At(x, "flipV"))) { c.Y = 2 * g.Center.Y - c.Y - c.H; c.FlipV = !c.FlipV; } } g.FlipH = g.FlipV = false; return g;
                }
            case "contentPart": _rep.Add(ImportSeverity.Lost, sc.Slide, "Mürekkep (el yazısı) içeriği alınmadı."); return null; default: return null;
        }
    }
    SlideElement? Shape(XElement e, Scope sc)
    {
        var ph = Ph(e); var pr = El(e, "spPr"); var chain = new List<XElement> { e }; string pt = At(ph, "type") ?? (ph != null ? "body" : ""); if (ph != null) { if (FindPh(sc.Layout, ph, false) is { } a) chain.Add(a); if (FindPh(sc.Master, ph, true) is { } b) chain.Add(b); }
        if (pt is "sldNum" or "ftr" or "dt" && !sc.Inherited) { if (pt == "sldNum") _d.Settings.ShowSlideNumbers = true; else if (pt == "ftr" && _d.Settings.Footer.Length == 0) _d.Settings.Footer = string.Concat(e.Descendants(A + "t").Select(t => t.Value)); return null; }
        var s = new ShapeElement { Role = pt switch { "title" or "ctrTitle" => TextRole.Title, "subTitle" => TextRole.Subtitle, "body" when ph != null => TextRole.Body, _ => TextRole.None } }; Xfrm(chain.Select(c => El(c, "spPr", "xfrm")).FirstOrDefault(x => x != null), s); if (s.W <= 0 && s.H <= 0) return null;
        var geoOwner = chain.Select(c => El(c, "spPr")).FirstOrDefault(c => El(c, "prstGeom") != null || El(c, "custGeom") != null); var gp = El(geoOwner, "prstGeom"); if (gp != null) { var g = At(gp, "prst") ?? "rect"; if (PresetShapes.Exists(g)) s.Geometry = g; foreach (var gd in Els(El(gp, "avLst"), "gd")) (s.Adjust ??= [])[At(gd, "name") ?? "adj"] = Num((At(gd, "fmla") ?? "val 0").Split(' ')[^1]); }
        else if (El(geoOwner, "custGeom") is { } cg) { using var o = PresetShapes.BuildCustom(cg, Math.Max(1, s.W), Math.Max(1, s.H)).Outline; s.CustomPath = o.ToSvgPathData(); s.PathW = Math.Max(1, s.W); s.PathH = Math.Max(1, s.H); }
        var style = El(e, "style"); Fill? fill = ReadFill(pr, sc); if (fill == null && El(style, "fillRef") is { } fr && Num(At(fr, "idx")) > 0) fill = ThemeFill(fr, sc); if (fill == null) foreach (var c in chain.Skip(1)) if ((fill = ReadFill(El(c, "spPr"), sc)) != null) break; s.Fill = fill ?? Fill.None;
        Stroke? inh = El(style, "lnRef") is { } lr && Num(At(lr, "idx")) > 0 && Color(lr, sc) is { } lc ? new(lc, ThemeLn((int)Num(At(lr, "idx")))) : null; foreach (var c in inh != null ? [e] : Enumerable.Reverse(chain)) inh = ReadStroke(El(c, "spPr", "ln"), sc, inh); s.Stroke = Vis(inh);
        s.Shadow = ReadShadow(pr, sc); s.IsTextBox = Bool(At(El(e, "nvSpPr", "cNvSpPr"), "txBox")) || (ph != null && s.Fill.Kind == FillKind.None && s.Stroke == null && s.Geometry == "rect"); var tx = El(e, "txBody"); if (tx != null) s.Text = Text(tx, chain, pt, ph != null, sc, Color(El(style, "fontRef"), sc)); if (s.Text.IsEmpty && ph != null && s.Fill.Kind == FillKind.None && s.Stroke == null) return null;
        if (!s.Text.IsEmpty) _rep.Texts++; if (!s.IsTextBox) _rep.Shapes++; if (El(pr, "sp3d") != null || El(pr, "scene3d") != null) _rep.Add(ImportSeverity.Partial, sc.Slide, "3B şekil efekti düz şekle çevrildi."); return s;
    }
    Fill? ThemeFill(XElement fr, Scope sc) { var c = Color(fr, sc); int i = (int)Num(At(fr, "idx")); var st = i >= 1001 ? El(_themeXml, "themeElements", "fmtScheme", "bgFillStyleLst")?.Elements().ElementAtOrDefault(i - 1001) : El(_themeXml, "themeElements", "fmtScheme", "fillStyleLst")?.Elements().ElementAtOrDefault(i - 1); if (st != null && st.Name.LocalName == "gradFill" && ReadFill(new XElement("x", st), sc, c) is { } g) return g; return c is { } k ? Fill.Solid(k) : null; }
    double ThemeLn(int i) => Emu(At(El(_themeXml, "themeElements", "fmtScheme", "lnStyleLst")?.Elements().ElementAtOrDefault(i - 1), "w"), .75) is var w && w > 0 ? w : .75;

    SlideElement? Picture(XElement e, Scope sc)
    {
        var nv = e.Elements().FirstOrDefault(x => x.Name.LocalName == "nvPicPr"); var np = El(nv, "nvPr"); var v = El(np, "videoFile") ?? El(np, "audioFile"); var bf = El(e, "blipFill"); var a = Blip(El(bf, "blip"), sc, out int al); var x = El(e, "spPr", "xfrm"); var ph = Ph(e); if (x == null && ph != null) x = El(FindPh(sc.Layout, ph, false), "spPr", "xfrm");
        if (v != null || np?.Descendants().Any(d => d.Name.LocalName == "media") == true)
        {
            var m = new MediaElement { IsVideo = v?.Name.LocalName != "audioFile", PosterId = a?.Id }; Xfrm(x, m); var emb = np!.Descendants().FirstOrDefault(d => d.Name.LocalName == "media"); var rid = (string?)emb?.Attribute(R + "embed") ?? (string?)v?.Attribute(R + "link"); var rel = sc.Part.DataPartReferenceRelationships.FirstOrDefault(r => r.Id == rid);
            if (rel != null) { using var ms = rel.DataPart.GetStream(); m.MediaId = _sink.Add(ms, Path.GetFileName(rel.Uri.ToString()), m.IsVideo ? MediaKind.Video : MediaKind.Audio).Id; _rep.Media++; }
            else if (rid != null && sc.Part.ExternalRelationships.FirstOrDefault(r => r.Id == rid) is { } ex) { if (ex.Uri.IsAbsoluteUri && !ex.Uri.IsFile) { _rep.Add(ImportSeverity.Lost, sc.Slide, "İnternetteki video alınmadı; kapak görseli bırakıldı."); goto image; } m.MediaId = _sink.AddLink(ex.Uri.IsAbsoluteUri ? ex.Uri.LocalPath : ex.Uri.ToString(), m.IsVideo ? MediaKind.Video : MediaKind.Audio).Id; _rep.Add(ImportSeverity.Partial, sc.Slide, "Medya dosyaya gömülü değil; bağlantı olarak eklendi."); } else goto image; return m;
        }
    image: if (a == null) return null; var i = new ImageElement { MediaId = a.Id, Opacity = al }; Xfrm(x, i); if (i.W <= 0) return null; var sr = El(bf, "srcRect"); double C(string n) => Math.Clamp(Num(At(sr, n)) / 100000, 0, .99); i.CropL = C("l"); i.CropT = C("t"); i.CropR = C("r"); i.CropB = C("b"); var g = El(e, "spPr", "prstGeom"); if (At(g, "prst") is { } gg && PresetShapes.Exists(gg)) i.Mask = gg; foreach (var gd in Els(El(g, "avLst"), "gd")) (i.MaskAdjust ??= [])[At(gd, "name") ?? "adj"] = Num((At(gd, "fmla") ?? "val 0").Split(' ')[^1]);
        i.Stroke = Vis(ReadStroke(El(e, "spPr", "ln"), sc, null)); i.Shadow = ReadShadow(El(e, "spPr"), sc); i.Grayscale = El(bf, "blip", "grayscl") != null; i.Brightness = Num(At(El(bf, "blip", "lum"), "bright")) / 1000; if (El(bf, "blip", "duotone") != null) _rep.Add(ImportSeverity.Partial, sc.Slide, "Görseldeki çift ton efekti alınmadı."); _rep.Images++; return i;
    }
    SlideElement Connector(XElement e, Scope sc)
    {
        var t = new ShapeElement(); var pr = El(e, "spPr"); Xfrm(El(pr, "xfrm"), t); var c = new ConnectorElement(); var geo = At(El(pr, "prstGeom"), "prst") ?? "line"; c.Kind = geo.StartsWith("bent") ? ConnectorKind.Elbow : geo.StartsWith("curved") ? ConnectorKind.Curved : ConnectorKind.Straight;
        Pt L(bool end) { double x = end != t.FlipH ? t.W : 0, y = end != t.FlipV ? t.H : 0; return new Pt(t.X + x, t.Y + y).RotateAround(t.Center, t.Rotation); } c.SetPoints(L(false), L(true)); c.Vertical = Math.Round(t.Rotation / 90) % 2 == 1; if (geo.EndsWith('2')) { c.Bend = 1; } var adj = El(pr, "prstGeom", "avLst", "gd"); if (adj != null) c.Bend = Math.Clamp(Num((At(adj, "fmla") ?? "val 50000").Split(' ')[^1]) / 100000, -5, 5);
        var st = El(e, "style", "lnRef"); var s = ReadStroke(El(pr, "ln"), sc, Color(st, sc) is { } sc0 ? new(sc0, ThemeLn((int)Num(At(st, "idx"), 1))) : new("text", .75)); c.Stroke = s ?? new("text", .75); ArrowHead H(string n) => At(El(pr, "ln", n), "type") switch { "triangle" => ArrowHead.Triangle, "arrow" => ArrowHead.Arrow, "oval" => ArrowHead.Oval, "diamond" => ArrowHead.Diamond, "stealth" => ArrowHead.Stealth, _ => ArrowHead.None }; c.StartHead = H("headEnd"); c.EndHead = H("tailEnd");
        var nv = El(e, "nvCxnSpPr", "cNvCxnSpPr"); if (El(nv, "stCxn") is { } a) { c.StartId = At(a, "id"); c.StartSite = (int)Num(At(a, "idx")); } if (El(nv, "endCxn") is { } b) { c.EndId = At(b, "id"); c.EndSite = (int)Num(At(b, "idx")); } c.Shadow = ReadShadow(pr, sc); _rep.Shapes++; return c;
    }
    SlideElement? Frame(XElement e, Scope sc)
    {
        var gd = El(e, "graphic", "graphicData"); var uri = At(gd, "uri") ?? ""; var tmp = new ShapeElement(); Xfrm(El(e, "xfrm"), tmp);
        if (El(gd, "tbl") is { } t) { var r = Table(t, sc); r.X = tmp.X; r.Y = tmp.Y; r.SyncSize(); _rep.Tables++; return r; }
        if (uri.EndsWith("/chart")) { var id = (string?)El(gd, "chart")?.Attribute(R + "id"); if (id != null && sc.Part.TryGetPartById(id, out var cp)) { var c = Chart(Root(cp), sc); if (c != null) { c.Bounds = tmp.Bounds; _rep.Charts++; return c; } } _rep.Add(ImportSeverity.Lost, sc.Slide, "Grafik verisi okunamadı."); return null; }
        if (uri.EndsWith("/diagram"))
        {
            var dp = sc.Part.Parts.Select(p => p.OpenXmlPart).FirstOrDefault(p => p.ContentType.Contains("diagramDrawing") && !_usedDgm.Contains(p.Uri)); if (dp != null) { _usedDgm.Add(dp.Uri); var g = new GroupElement(); var dsc = new Scope { Part = dp, Map = sc.Map, Slide = sc.Slide }; foreach (var c in Children(El(Root(dp), "spTree")))
                {
                    var tx = El(c, "txXfrm"); foreach (var o in Read(c, dsc, null))
                    {
                        if (tx != null && o is ShapeElement so && !so.Text.IsEmpty) { var q = new ShapeElement(); Xfrm(tx, q); var tr = SlideRenderer.GeometryOf(so).TextRect; var b = so.Text; b.InsetL += q.X - so.X - tr.X; b.InsetT += q.Y - so.Y - tr.Y; b.InsetR += so.X + tr.R - q.X - q.W; b.InsetB += so.Y + tr.B - q.Y - q.H; }
                        g.Children.Add(o);
                    }
                } foreach (var c in g.Children) c.Move(tmp.X, tmp.Y); if (g.Children.Count > 0) { g.FitToChildren(); _rep.Add(ImportSeverity.Partial, sc.Slide, "SmartArt, düzenlenebilir şekil grubuna çevrildi."); return g; } }
            _rep.Add(ImportSeverity.Lost, sc.Slide, "SmartArt çizimi dosyada bulunamadı."); return null;
        }
        if (uri.EndsWith("/ole") || uri.EndsWith("/oleObject")) { var pic = gd?.Descendants().FirstOrDefault(x => x.Name.LocalName == "pic"); if (pic != null && Picture(pic, sc) is ImageElement im) { im.Bounds = tmp.Bounds; _rep.Add(ImportSeverity.Partial, sc.Slide, "Gömülü belge (OLE) görsel olarak alındı."); return im; } }
        _rep.Add(ImportSeverity.Lost, sc.Slide, uri.Contains("chartex") ? "Yeni nesil grafik türü (şelale, ağaç haritası vb.) desteklenmiyor." : "Desteklenmeyen gömülü nesne alınmadı."); return null;
    }
    readonly HashSet<Uri> _usedDgm = [];

    // ---- metin ----
    TextBody Text(XElement tx, List<XElement> chain, string pt, bool isPh, Scope sc, ColorRef? fontRef, bool cell = false)
    {
        var b = new TextBody { Paragraphs = [] }; var bps = chain.Select(c => El(c, "txBody", "bodyPr")).Where(x => x != null).ToList(); if (bps.Count == 0 && El(tx, "bodyPr") is { } own) bps.Add(own); string? BA(string n) => bps.Select(x => At(x, n)).FirstOrDefault(v => v != null);
        if (!cell) { b.InsetL = Emu(BA("lIns"), 7.2); b.InsetR = Emu(BA("rIns"), 7.2); b.InsetT = Emu(BA("tIns"), 3.6); b.InsetB = Emu(BA("bIns"), 3.6); b.Anchor = BA("anchor") switch { "ctr" => VAlign.Middle, "b" => VAlign.Bottom, _ => VAlign.Top }; b.Wrap = BA("wrap") != "none"; b.VertRotation = BA("vert") switch { "vert" or "eaVert" => 90, "vert270" => 270, _ => 0 }; }
        var fit = bps.SelectMany(x => x!.Elements()).FirstOrDefault(x => x.Name.LocalName is "normAutofit" or "spAutoFit" or "noAutofit"); b.AutoFit = fit?.Name.LocalName switch { "normAutofit" => AutoFitMode.Shrink, _ => AutoFitMode.None }; if (Num(BA("numCol"), 1) > 1) _rep.Add(ImportSeverity.Partial, sc.Slide, "Çok sütunlu metin tek sütuna çevrildi.");
        var ls = new List<XElement?>(); foreach (var c in chain) ls.Add(El(c, "txBody", "lstStyle")); if (chain.Count == 0) ls.Add(El(tx, "lstStyle")); var ts = El(sc.Master, "txStyles"); ls.Add(isPh ? El(ts, pt is "title" or "ctrTitle" ? "titleStyle" : pt is "body" or "subTitle" or "obj" or "" ? "bodyStyle" : "otherStyle") : El(ts, "otherStyle"));
        foreach (var p in Els(tx, "p"))
        {
            var pp = El(p, "pPr"); int lv = (int)Math.Clamp(Num(At(pp, "lvl")), 0, 8); var lvs = ls.Select(l => El(l, $"lvl{lv + 1}pPr")).Where(x => x != null).ToList(); var pps = new[] { pp }.Concat(lvs).Where(x => x != null).ToList(); string? PA(string n) => pps.Select(x => At(x, n)).FirstOrDefault(v => v != null); XElement? PE(string n) => pps.Select(x => El(x, n)).FirstOrDefault(v => v != null);
            var q = new Paragraph { Level = lv, Align = PA("algn") switch { "ctr" => HAlign.Center, "r" => HAlign.Right, "just" or "dist" => HAlign.Justify, _ => HAlign.Left } }; var rps = lvs.Select(x => El(x, "defRPr")).Where(x => x != null).ToList(); var baseSt = Style(rps, sc, fontRef);
            double sz = baseSt.Size; double rs = Els(p, "r").Select(r => Num(At(El(r, "rPr"), "sz")) / 100).DefaultIfEmpty(0).Max(); if (rs > 0) sz = rs; if (PE("lnSpc") is { } l) q.LineSpacing = El(l, "spcPct") is { } pc ? Math.Clamp(Num(At(pc, "val"), 100000) / 100000, .3, 5) : Math.Clamp(Num(At(El(l, "spcPts"), "val"), sz * 120) / 100 / (sz * 1.2), .3, 5); double Sp(string n) => PE(n) is { } x ? El(x, "spcPts") is { } a ? Num(At(a, "val")) / 100 : Num(At(El(x, "spcPct"), "val")) / 100000 * sz * 1.2 : 0; q.SpaceBefore = Sp("spcBef"); q.SpaceAfter = Sp("spcAft");
            var bu = pps.SelectMany(x => x!.Elements().Where(y => y.Name.LocalName is "buNone" or "buChar" or "buAutoNum" or "buBlip")).FirstOrDefault(); switch (bu?.Name.LocalName) { case "buChar": q.Bullet = BulletKind.Char; q.BulletChar = Sym(At(bu, "char") ?? "•", At(PE("buFont"), "typeface") ?? ""); break; case "buAutoNum": q.Bullet = (At(bu, "type") ?? "").StartsWith("alpha") ? BulletKind.Letter : BulletKind.Number; q.StartAt = (int)Num(At(bu, "startAt"), 1); break; case "buBlip": q.Bullet = BulletKind.Char; _rep.Add(ImportSeverity.Partial, sc.Slide, "Resimli madde işareti nokta olarak alındı."); break; } if (q.Bullet != BulletKind.None) q.BulletColor = Color(PE("buClr"), sc);
            foreach (var r in p.Elements())
                switch (r.Name.LocalName)
                {
                    case "r" or "fld": { var st = Style(new[] { El(r, "rPr") }.Concat(rps).ToList(), sc, fontRef); var txt = (El(r, "t")?.Value ?? "").Replace('\n', ' ').Replace("\t", "    "); if (new[] { El(r, "rPr") }.Concat(rps).Select(z => At(z, "cap")).FirstOrDefault(v => v != null) == "all") txt = txt.ToUpper(new CultureInfo(At(El(r, "rPr"), "lang") is { } lg && lg.StartsWith("tr") ? "tr-TR" : "en-US")); if (txt.Length > 0) q.Runs.Add(new(txt, st)); break; }
                    case "br": q.Runs.Add(new("\v", q.Runs.Count > 0 ? q.Runs[^1].Style : Style(new[] { El(r, "rPr") }.Concat(rps).ToList(), sc, fontRef))); break;
                    case "m" or "AlternateContent" or "oMathPara": _rep.Add(ImportSeverity.Lost, sc.Slide, "Matematik denklemi alınmadı."); break;
                }
            q.EndStyle = Style(new[] { El(p, "endParaRPr") }.Concat(rps).ToList(), sc, fontRef); if (q.Runs.Count == 0) q.Bullet = BulletKind.None; q.Normalize(); b.Paragraphs.Add(q);
        }
        if (b.Paragraphs.Count == 0) b.Paragraphs.Add(new()); return b;
        static string Sym(string c, string font) => font.StartsWith("Wingdings") && c.Length > 0 ? (char)(c[0] & 0xFF) switch { 'v' => "❖", '§' or 'n' => "▪", 'ü' => "✓", 'q' => "❑", 'Ø' => "➢", 'à' => "→", 'l' => "●", _ => "•" } : c.Length > 0 && c[0] >= 0xF000 && c[0] <= 0xF0FF ? c[0] switch { '\uF0A7' or '\uF06E' => "▪", '\uF0FC' => "✓", '\uF0D8' => "›", '\uF0E0' => "→", _ => "•" } : c is "§" ? "▪" : c is "ü" ? "✓" : c is "Ø" ? "›" : c is "o" ? "○" : c.Length == 0 ? "•" : c;
    }
    TextStyle Style(List<XElement?> c, Scope sc, ColorRef? fontRef)
    {
        string? V(string n) => c.Select(x => At(x, n)).FirstOrDefault(v => v != null); XElement? E(string n) => c.Select(x => El(x, n)).FirstOrDefault(v => v != null); ColorRef? col = null; bool first = true; foreach (var x in c) { if (x != null) { col = Color(El(x, "solidFill"), sc) ?? (El(x, "gradFill") is { } g ? Color(Els(El(g, "gsLst"), "gs").FirstOrDefault(), sc) : null) ?? (El(x, "noFill") != null ? ColorRef.Transparent : (ColorRef?)null); if (col != null) break; } if (first && fontRef != null) { first = false; if (c.Count > 0 && c[0] != null && Color(El(c[0], "solidFill"), sc) is { } own) { col = own; break; } col = fontRef; break; } first = false; }
        var f = At(E("latin"), "typeface"); string? link = null; if (El(c.FirstOrDefault(), "hlinkClick") is { } h && (string?)h.Attribute(R + "id") is { Length: > 0 } hid) link = sc.Part.HyperlinkRelationships.FirstOrDefault(r => r.Id == hid)?.Uri.ToString();
        return new() { Size = Math.Clamp(Num(V("sz"), 1800) / 100, 1, 4000), Bold = Bool(V("b")), Italic = Bool(V("i")), Underline = V("u") is { } u && u != "none", Strike = V("strike") is "sngStrike" or "dblStrike", Spacing = Num(V("spc")) / 100, Baseline = (int)(Num(V("baseline")) / 1000), Color = col ?? Tx, Highlight = Color(E("highlight"), sc), Font = f switch { null or "" or "+mn-lt" => _altFonts?.B ?? "+b", "+mj-lt" => _altFonts?.H ?? "+h", _ => f }, Link = link };
    }

    // ---- tablo ----
    TableElement Table(XElement t, Scope sc)
    {
        var e = new TableElement { StyleId = "none", HeaderRow = Bool(At(El(t, "tblPr"), "firstRow")), Banded = Bool(At(El(t, "tblPr"), "bandRow")), FirstColumn = Bool(At(El(t, "tblPr"), "firstCol")) }; foreach (var g in Els(El(t, "tblGrid"), "gridCol")) e.ColWidths.Add(Math.Max(1, Emu(At(g, "w"))));
        var sid = El(t, "tblPr", "tableStyleId")?.Value ?? ""; (e.StyleId, var acc) = sid.ToUpperInvariant() switch { "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}" => ("office", 1), "{21E4AEA4-8DFA-4A89-87EB-49C32662AFE0}" => ("office", 2), "{F5AB1C69-6EDB-4FF4-983F-18BD219EF322}" => ("office", 3), "{00A15C55-8517-42AA-B614-E9B94910E393}" => ("office", 4), "{7DF18680-E054-41AD-8BC1-D1AEF772440D}" => ("office", 5), "{93296810-A885-4BE3-A3E7-6D5BEEA58F35}" => ("office", 6), "{5940675A-B579-460E-94D1-54222C63F5DA}" => ("grid", 1), "{2D5ABB26-0587-4C30-8999-92F81FD0307C}" or "" => ("none", 1), _ => ("minimal", 1) }; e.Accent = "accent" + acc; if (e.StyleId == "minimal") _rep.Add(ImportSeverity.Partial, sc.Slide, "Tablo stili benzer bir hazır stille gösteriliyor.");
        foreach (var r in Els(t, "tr"))
        {
            e.RowHeights.Add(Math.Max(1, Emu(At(r, "h")))); var row = new List<TableCell>();
            foreach (var c in Els(r, "tc"))
            {
                var pr = El(c, "tcPr"); var cell = new TableCell { RowSpan = (int)Math.Max(1, Num(At(c, "rowSpan"), 1)), ColSpan = (int)Math.Max(1, Num(At(c, "gridSpan"), 1)), Merged = Bool(At(c, "hMerge")) || Bool(At(c, "vMerge")) }; if (cell.Merged) cell.RowSpan = cell.ColSpan = 1; if (El(c, "txBody") is { } tx) cell.Text = Text(tx, [], "", false, sc, null, true); if (!cell.Text.IsEmpty) _rep.Texts++;
                cell.Text.InsetL = Emu(At(pr, "marL"), 7.2); cell.Text.InsetR = Emu(At(pr, "marR"), 7.2); cell.Text.InsetT = Emu(At(pr, "marT"), 3.6); cell.Text.InsetB = Emu(At(pr, "marB"), 3.6); cell.Text.VertRotation = At(pr, "vert") switch { "vert" or "eaVert" => 90, "vert270" => 270, _ => 0 }; cell.Text.Anchor = At(pr, "anchor") switch { "ctr" => VAlign.Middle, "b" => VAlign.Bottom, _ => VAlign.Top }; cell.Fill = ReadFill(pr, sc) is { } f && (f.Kind != FillKind.None || e.StyleId != "none") ? f : null;
                var b = new CellBorder { L = ReadStroke(El(pr, "lnL"), sc, null), T = ReadStroke(El(pr, "lnT"), sc, null), R = ReadStroke(El(pr, "lnR"), sc, null), B = ReadStroke(El(pr, "lnB"), sc, null) }; if (b.L != null || b.T != null || b.R != null || b.B != null) cell.Border = b; row.Add(cell);
            }
            while (row.Count < e.Cols) row.Add(ElementOps.NewCell()); if (row.Count > e.Cols) row.RemoveRange(e.Cols, row.Count - e.Cols); for (int i = 0; i < row.Count; i++) row[i].ColSpan = Math.Min(row[i].ColSpan, e.Cols - i); e.Cells.Add(row);
        }
        for (int r = 0; r < e.Rows; r++) foreach (var c in e.Cells[r]) c.RowSpan = Math.Min(c.RowSpan, e.Rows - r); SlideRenderer.FitTableRows(e, _d.Theme); return e;
    }

    // ---- grafik ----
    ChartElement? Chart(XElement x, Scope sc)
    {
        var ch = El(x, "chart"); var pa = El(ch, "plotArea"); if (pa == null) return null; var plots = pa.Elements().Where(e => e.Name.LocalName.EndsWith("Chart")).ToList(); if (plots.Count == 0) return null; var p = plots[0]; var name = p.Name.LocalName; var c = new ChartElement();
        c.Kind = name switch { "barChart" or "bar3DChart" => At(El(p, "barDir"), "val") == "bar" ? ChartKind.Bar : ChartKind.Column, "lineChart" or "line3DChart" or "stockChart" => ChartKind.Line, "pieChart" or "pie3DChart" or "ofPieChart" => ChartKind.Pie, "doughnutChart" => ChartKind.Doughnut, "areaChart" or "area3DChart" => ChartKind.Area, "scatterChart" or "bubbleChart" => ChartKind.Scatter, _ => ChartKind.Column };
        if (name is "radarChart" or "surfaceChart" or "surface3DChart" or "stockChart" or "bubbleChart" or "ofPieChart") _rep.Add(ImportSeverity.Partial, sc.Slide, $"Desteklenmeyen grafik türü ({name switch { "radarChart" => "radar", "stockChart" => "borsa", "bubbleChart" => "kabarcık", "ofPieChart" => "pastadan pasta", _ => "yüzey" }}) en yakın türe çevrildi, verisi korundu."); else if (name.Contains("3D")) _rep.Add(ImportSeverity.Partial, sc.Slide, "3B grafik iki boyutlu alındı."); if (plots.Count > 1) _rep.Add(ImportSeverity.Partial, sc.Slide, "Birleşik grafikteki seriler tek türe çevrildi.");
        c.Stacked = At(El(p, "grouping"), "val") is "stacked" or "percentStacked"; c.Percent = At(El(p, "grouping"), "val") == "percentStacked"; c.VaryColors = c.Kind is ChartKind.Pie or ChartKind.Doughnut || Bool(At(El(p, "varyColors"), "val")) && Els(p, "ser").Count() == 1 && Els(p, "ser").First().Elements().Any(e => e.Name.LocalName == "dPt"); static IEnumerable<XElement> Pts(XElement? h) => h?.Descendants().Where(e => e.Name.LocalName == "pt") ?? [];
        foreach (var s in plots.SelectMany(q => Els(q, "ser")))
        {
            var se = new ChartSeries { Name = Pts(El(s, "tx")).Select(e => El(e, "v")?.Value).FirstOrDefault() ?? El(s, "tx", "v")?.Value ?? $"Seri {c.Series.Count + 1}" }; var val = El(s, "val") ?? El(s, "yVal"); int n = (int)Num(At(val?.Descendants().FirstOrDefault(e => e.Name.LocalName == "ptCount"), "val")); var arr = new double?[Math.Clamp(n, 0, 5000)]; foreach (var q in Pts(val)) { int i = (int)Num(At(q, "idx")); if (i < arr.Length && El(q, "v")?.Value is { } v) arr[i] = Num(v); } se.Values = [.. arr];
            if (El(s, "xVal") is { } xv) { var xs = Pts(xv).Select(q => El(q, "v")?.Value).ToList(); se.XValues = xs.Count > 0 && xs.All(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) ? xs.Select(v => Num(v)).ToList() : null; }
            if (c.Categories.Count == 0 && El(s, "cat") is { } cat) { int cn = (int)Num(At(cat.Descendants().FirstOrDefault(e => e.Name.LocalName == "ptCount"), "val")); var l = new string[Math.Clamp(cn, 0, 5000)]; Array.Fill(l, ""); foreach (var q in Pts(cat.Descendants().FirstOrDefault(e => e.Name.LocalName == "lvl") ?? cat)) { int i = (int)Num(At(q, "idx")); if (i < l.Length) l[i] = El(q, "v")?.Value ?? ""; } c.Categories = [.. l]; }
            var sp = El(s, "spPr"); se.Color = Color(El(sp, "solidFill"), sc) ?? Color(El(sp, "ln", "solidFill"), sc) ?? Color(El(s, "marker", "spPr", "solidFill"), sc); if (c.Kind == ChartKind.Line && Bool(At(El(s, "smooth"), "val"))) c.Smooth = true; if (s.Descendants().Any(e => e.Name.LocalName is "showVal" or "showPercent" && Bool(At(e, "val")))) c.ShowLabels = true;
            if (c.Series.Count == 0) { var dp = Els(s, "dPt").Select(d => (I: (int)Num(At(El(d, "idx"), "val")), C: Color(El(d, "spPr", "solidFill"), sc))).Where(d => d.C != null).ToList(); if (dp.Count > 0 && c.VaryColors) { c.PointColors = []; for (int i = 0; i <= dp.Max(d => d.I) && i < 500; i++) c.PointColors.Add(dp.FirstOrDefault(d => d.I == i).C ?? _d.Theme.ChartColor(i)); } } c.Series.Add(se);
        }
        if (c.Series.Count == 0) return null; int cst = (int)Num(At(x.Elements().FirstOrDefault(e => e.Name.LocalName == "style"), "val"), 2) - 1; if (cst % 8 is >= 2 && !c.VaryColors) for (int i = 0; i < c.Series.Count; i++) c.Series[i].Color ??= new ColorRef("accent" + (cst % 8 - 1), 0, (int)(-40 + 90.0 * (i + .5) / c.Series.Count), 100);
        if (c.Kind == ChartKind.Bar && At(El(pa.Elements().FirstOrDefault(e => e.Name.LocalName is "catAx" or "dateAx"), "scaling", "orientation"), "val") != "maxMin") { c.Categories.Reverse(); foreach (var se in c.Series) { while (se.Values.Count < c.Categories.Count) se.Values.Add(null); se.Values.Reverse(); } }
        if (c.Categories.Count == 0 && c.Kind != ChartKind.Scatter) c.Categories = Enumerable.Range(1, c.Series.Max(s => s.Values.Count)).Select(i => i.ToString()).ToList(); if (Els(p, "dLbls").Descendants().Any(e => e.Name.LocalName is "showVal" or "showPercent" && Bool(At(e, "val")))) c.ShowLabels = true;
        static string? Tx(XElement? t) => t == null ? null : string.Concat(t.Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value)) is { Length: > 0 } s ? s : null; c.Title = Tx(El(ch, "title")); if (c.Title == null && El(ch, "title") != null && !Bool(At(El(ch, "autoTitleDeleted"), "val")) && c.Series.Count == 1) c.Title = c.Series[0].Name; c.Legend = At(El(ch, "legend", "legendPos"), "val") switch { "r" or "tr" or "l" => LegendPos.Right, "t" => LegendPos.Top, "b" => LegendPos.Bottom, _ => El(ch, "legend") != null ? LegendPos.Right : LegendPos.None };
        var va = pa.Elements().Where(e => e.Name.LocalName == "valAx").ToList(); var ca = pa.Elements().FirstOrDefault(e => e.Name.LocalName is "catAx" or "dateAx"); var y = c.Kind == ChartKind.Scatter ? va.ElementAtOrDefault(1) : va.FirstOrDefault(); if (c.Kind == ChartKind.Scatter) ca = va.FirstOrDefault(); c.ShowGrid = El(y, "majorGridlines") != null; c.ShowAxes = !(Bool(At(El(y, "delete"), "val")) && Bool(At(El(ca, "delete"), "val"))); bool bar = c.Kind == ChartKind.Bar; c.XTitle = Tx(El(bar ? y : ca, "title")); c.YTitle = Tx(El(bar ? ca : y, "title")); if (At(El(y, "scaling", "min"), "val") is { } mn) c.YMin = Num(mn); if (At(El(y, "scaling", "max"), "val") is { } mx) c.YMax = Num(mx); if (At(El(y, "numFmt"), "formatCode") is { } fc && fc.All(q => "#,0.%".Contains(q)) && !c.Percent) c.NumberFormat = fc; if (At(El(p, "gapWidth"), "val") is { } gw) c.GapWidth = (int)Num(gw, 150);
        var tp = El(ca, "txPr") ?? El(y, "txPr") ?? El(x, "txPr"); var dr = tp?.Descendants().FirstOrDefault(e => e.Name.LocalName == "defRPr"); if (At(dr, "sz") is { } fs) c.FontSize = Num(fs) / 100; else c.FontSize = 12; if (Color(El(dr, "solidFill"), sc) is { } tc) c.TextColor = tc; return c;
    }

    // ---- geçiş ve animasyon ----
    void ReadTransition(XElement x, Slide s, int n)
    {
        var ts = x.Descendants().Where(e => e.Name.LocalName == "transition").ToList(); if (ts.Count == 0) return; var t = ts[0]; var tr = s.Transition; tr.OnClick = Bool(At(t, "advClick"), true); if (At(t, "advTm") is { } a) tr.AutoAfterMs = (int)Num(a); tr.DurationMs = t.Attributes().FirstOrDefault(q => q.Name.LocalName == "dur") is { } d ? (int)Num(d.Value) : At(t, "spd") switch { "slow" => 1500, "med" => 900, _ => 500 };
        var k = t.Elements().FirstOrDefault(e => e.Name.LocalName is not ("sndAc" or "extLst")); if (k == null) return; tr.Direction = At(k, "dir") switch { "r" => Dir.Right, "u" => Dir.Up, "d" => Dir.Down, _ => Dir.Left }; tr.Kind = k.Name.LocalName switch { "fade" => TransitionKind.Fade, "push" => TransitionKind.Push, "wipe" => TransitionKind.Wipe, "split" => TransitionKind.Split, "zoom" or "warp" => TransitionKind.Zoom, "morph" => TransitionKind.Morph, _ => TransitionKind.Fade }; if (k.Name.LocalName == "split" && At(k, "orient") is null or "horz" && k.Name.LocalName == "split") tr.Direction = Dir.Up; if (k.Name.LocalName is not ("fade" or "push" or "wipe" or "split" or "zoom" or "morph" or "warp")) _rep.Add(ImportSeverity.Partial, n, "Desteklenmeyen slayt geçişi Solma ile değiştirildi.");
    }
    void ReadTiming(XElement x, Slide s, int n, Dictionary<string, SlideElement> ids)
    {
        var tm = El(x, "timing"); if (tm == null) return; var top = s.Elements.Select(e => e.Id).ToHashSet();
        foreach (var md in tm.Descendants().Where(e => e.Name.LocalName == "cMediaNode")) if (At(md.Descendants().FirstOrDefault(e => e.Name.LocalName == "spTgt"), "spid") is { } id && ids.TryGetValue(id, out var el) && el is MediaElement m) { m.Volume = (int)(Num(At(md, "vol"), 50000) / 1000); m.Muted = Bool(At(md, "mute")); m.Loop = At(El(md, "cTn"), "repeatCount") == "indefinite"; }
        var main = tm.Descendants().FirstOrDefault(e => e.Name.LocalName == "cTn" && At(e, "nodeType") == "mainSeq"); if (main == null) return;
        foreach (var c in main.Descendants().Where(e => e.Name.LocalName == "cTn" && At(e, "presetClass") != null))
        {
            var cls = At(c, "presetClass"); var id = At(c.Descendants().FirstOrDefault(e => e.Name.LocalName == "spTgt"), "spid"); if (id == null || !ids.TryGetValue(id, out var el)) continue; if (cls == "mediacall") { if (el is MediaElement me && At(c, "nodeType") is "withEffect" or "afterEffect" && el is MediaElement mm) mm.Start = MediaStart.Auto; continue; } if (!top.Contains(el.Id)) { _rep.Add(ImportSeverity.Partial, n, "Grup içindeki nesnenin animasyonu alınmadı."); continue; }
            int pid = (int)Num(At(c, "presetID")), sub = (int)Num(At(c, "presetSubtype")); var a = new ElementAnimation { TargetId = el.Id, Category = cls switch { "exit" => AnimCategory.Exit, "emph" => AnimCategory.Emphasis, "path" => AnimCategory.Motion, _ => AnimCategory.Entrance }, Trigger = At(c, "nodeType") switch { "withEffect" => AnimTrigger.WithPrevious, "afterEffect" => AnimTrigger.AfterPrevious, _ => AnimTrigger.OnClick } }; bool exact = true;
            a.Direction = sub switch { 8 => Dir.Left, 2 => Dir.Right, 1 => Dir.Up, _ => Dir.Down };
            if (a.Category is AnimCategory.Entrance or AnimCategory.Exit) { (a.Effect, exact) = pid switch { 1 => (AnimEffect.Appear, true), 2 => (AnimEffect.Slide, true), 10 => (AnimEffect.Fade, true), 22 => (AnimEffect.Wipe, true), 23 or 53 => (AnimEffect.Zoom, true), 42 or 47 => (AnimEffect.Float, true), _ => (AnimEffect.Fade, false) }; if (pid == 47) a.Direction = Dir.Up; }
            else if (a.Category == AnimCategory.Emphasis) { (a.Effect, exact) = pid switch { 8 => (AnimEffect.Spin, true), 6 => (AnimEffect.GrowShrink, true), 26 => (AnimEffect.Pulse, true), _ => (AnimEffect.Pulse, false) }; if (pid == 8) a.Amount = Num(At(c.Descendants().FirstOrDefault(e => e.Name.LocalName == "animRot"), "by"), 21600000) / 60000; if (pid == 6) a.Amount = Num(At(c.Descendants().FirstOrDefault(e => e.Name.LocalName == "by"), "x"), 150000) / 1000; }
            else { a.Effect = AnimEffect.Path; var nums = System.Text.RegularExpressions.Regex.Matches(At(c.Descendants().FirstOrDefault(e => e.Name.LocalName == "animMotion"), "path") ?? "", @"-?\d*\.?\d+(?:[eE]-?\d+)?").Select(m => Num(m.Value)).ToList(); if (nums.Count >= 4) { a.Dx = nums[^2] * _d.Width; a.Dy = nums[^1] * _d.Height; } exact = nums.Count == 4; }
            a.DurationMs = (int)c.Descendants().Where(e => e.Name.LocalName == "cTn" && e != c).Select(e => Num(At(e, "dur")) * (Bool(At(e, "autoRev")) ? 2 : 1)).DefaultIfEmpty(500).Max(); if (a.DurationMs <= 1) a.DurationMs = a.Effect == AnimEffect.Appear ? 1 : 500; a.DelayMs = (int)Num(At(El(c, "stCondLst", "cond"), "delay")); var rc = At(c, "repeatCount"); a.Repeat = rc == "indefinite" ? 0 : rc != null ? Math.Max(1, (int)(Num(rc) / 1000)) : 1; if (!exact) _rep.Add(ImportSeverity.Partial, n, "Desteklenmeyen bir animasyon en yakın efektle değiştirildi."); s.Animations.Add(a); _rep.Animations++;
        }
    }
}
