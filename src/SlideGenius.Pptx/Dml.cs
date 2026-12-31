using System.Globalization;
using System.Security;
using System.Text;
using SkiaSharp;
using SlideGenius.Core.Model;
using SlideGenius.Rendering;

namespace SlideGenius.Pptx;

/// <summary>DrawingML parçalarını üreten yardımcılar.</summary>
static class Dml
{
    public const string NsA = "http://schemas.openxmlformats.org/drawingml/2006/main", NsP = "http://schemas.openxmlformats.org/presentationml/2006/main", NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string NsMc = "http://schemas.openxmlformats.org/markup-compatibility/2006", NsP14 = "http://schemas.microsoft.com/office/powerpoint/2010/main", NsC = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    public static long E(double pt) => (long)Math.Round(pt * 12700);
    public static string X(string? s) => SecurityElement.Escape(new string((s ?? "").Where(c => c >= ' ' || c is '\n' or '\t').ToArray())) ?? "";
    public static string D(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    public static string Color(ColorRef c, double op = 1)
    {
        int alpha = (int)Math.Round(c.Alpha * op * 1000); var a = alpha < 100000 ? $"<a:alpha val=\"{alpha}\"/>" : "";
        if (c.Slot == null) return a == "" ? $"<a:srgbClr val=\"{c.Rgb:X6}\"/>" : $"<a:srgbClr val=\"{c.Rgb:X6}\">{a}</a:srgbClr>";
        var n = c.Slot switch { "bg" => "bg1", "text" => "tx1", "bg2" => "bg2", "text2" => "tx2", "link" => "hlink", var x => x };
        var m = c.Tint > 0 ? $"<a:lumMod val=\"{(100 - c.Tint) * 1000}\"/><a:lumOff val=\"{c.Tint * 1000}\"/>" : c.Tint < 0 ? $"<a:lumMod val=\"{(100 + c.Tint) * 1000}\"/>" : "";
        return m + a == "" ? $"<a:schemeClr val=\"{n}\"/>" : $"<a:schemeClr val=\"{n}\">{m}{a}</a:schemeClr>";
    }
    public static string Solid(ColorRef c, double op = 1) => c.Alpha == 0 ? "<a:noFill/>" : $"<a:solidFill>{Color(c, op)}</a:solidFill>";
    public static string Gradient(Fill f, double op)
    {
        var sb = new StringBuilder("<a:gradFill rotWithShape=\"1\"><a:gsLst>"); foreach (var s in f.Stops!.OrderBy(s => s.Pos)) sb.Append($"<a:gs pos=\"{(int)(Math.Clamp(s.Pos, 0, 1) * 100000)}\">{Color(s.Color, op)}</a:gs>"); sb.Append("</a:gsLst>");
        sb.Append(f.Radial ? "<a:path path=\"circle\"><a:fillToRect l=\"50000\" t=\"50000\" r=\"50000\" b=\"50000\"/></a:path>" : $"<a:lin ang=\"{(int)(ElementOps.Norm(f.Angle) * 60000)}\" scaled=\"0\"/>"); return sb.Append("</a:gradFill>").ToString();
    }
    public static string Line(Stroke? s, double op = 1, string extra = "", string tag = "a:ln", bool round = false)
    {
        if (s is not { Width: > 0 }) return $"<{tag}><a:noFill/></{tag}>";
        var dash = s.Dash switch { DashKind.Dash => "dash", DashKind.Dot => "sysDot", DashKind.DashDot => "dashDot", DashKind.LongDash => "lgDash", _ => null };
        return $"<{tag} w=\"{E(s.Width)}\"{(round ? " cap=\"rnd\"" : "")}>{Solid(s.Color, op)}{(dash != null ? $"<a:prstDash val=\"{dash}\"/>" : "")}{(round ? "<a:round/>" : "")}{extra}</{tag}>";
    }
    public static string Shadow(Shadow? s, double op = 1) => s == null ? "" : $"<a:effectLst><a:outerShdw blurRad=\"{E(s.Blur)}\" dist=\"{E(s.Distance)}\" dir=\"{(int)(ElementOps.Norm(s.Angle) * 60000)}\" algn=\"ctr\" rotWithShape=\"0\">{Color(s.Color, op)}</a:outerShdw></a:effectLst>";
    public static string Xfrm(SlideElement e, string tag = "a:xfrm", string inner = "") => $"<{tag}{(e.Rotation != 0 ? $" rot=\"{(long)(ElementOps.Norm(e.Rotation) * 60000)}\"" : "")}{(e.FlipH ? " flipH=\"1\"" : "")}{(e.FlipV ? " flipV=\"1\"" : "")}><a:off x=\"{E(e.X)}\" y=\"{E(e.Y)}\"/><a:ext cx=\"{Math.Max(0, E(e.W))}\" cy=\"{Math.Max(0, E(e.H))}\"/>{inner}</{tag}>";
    public static string Prst(string geo, IReadOnlyDictionary<string, double>? adj)
    {
        if (adj == null || adj.Count == 0) return $"<a:prstGeom prst=\"{geo}\"><a:avLst/></a:prstGeom>";
        var def = PresetShapes.DefaultAdjust(geo).Keys.ToList(); var sb = new StringBuilder($"<a:prstGeom prst=\"{geo}\"><a:avLst>");
        foreach (var (k, v) in adj) { var n = def.Contains(k) ? k : def.Count == 1 && k == "adj" ? def[0] : null; if (n != null) sb.Append($"<a:gd name=\"{n}\" fmla=\"val {(long)Math.Round(v)}\"/>"); } return sb.Append("</a:avLst></a:prstGeom>").ToString();
    }
    /// <summary>Skia yolunu düzenlenebilir özel geometriye çevirir.</summary>
    public static string CustGeom(SKPath path, double w, double h, bool fill)
    {
        const double K = 1000; long N(double v) => (long)Math.Round(v * K); string P(SKPoint p) => $"<a:pt x=\"{N(p.X)}\" y=\"{N(p.Y)}\"/>";
        var sb = new StringBuilder($"<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"{Math.Max(1, N(w))}\" h=\"{Math.Max(1, N(h))}\"{(fill ? "" : " fill=\"none\"")}>");
        using var it = path.CreateRawIterator(); var q = new SKPoint[4]; SKPathVerb v;
        while ((v = it.Next(q)) != SKPathVerb.Done)
            switch (v)
            {
                case SKPathVerb.Move: sb.Append($"<a:moveTo>{P(q[0])}</a:moveTo>"); break;
                case SKPathVerb.Line: sb.Append($"<a:lnTo>{P(q[1])}</a:lnTo>"); break;
                case SKPathVerb.Quad: sb.Append($"<a:quadBezTo>{P(q[1])}{P(q[2])}</a:quadBezTo>"); break;
                case SKPathVerb.Cubic: sb.Append($"<a:cubicBezTo>{P(q[1])}{P(q[2])}{P(q[3])}</a:cubicBezTo>"); break;
                case SKPathVerb.Conic: var c = SKPath.ConvertConicToQuads(q[0], q[1], q[2], it.ConicWeight(), 2); for (int i = 1; i + 1 < c.Length; i += 2) sb.Append($"<a:quadBezTo>{P(c[i])}{P(c[i + 1])}</a:quadBezTo>"); break;
                case SKPathVerb.Close: sb.Append("<a:close/>"); break;
            }
        return sb.Append("</a:path></a:pathLst></a:custGeom>").ToString();
    }

    static string FontXml(string f) { var n = f switch { "+h" => "+mj-lt", "+b" or "" => "+mn-lt", _ => X(f) }; return f is "+h" or "+b" or "" ? $"<a:latin typeface=\"{n}\"/>" : $"<a:latin typeface=\"{n}\"/><a:cs typeface=\"{n}\"/>"; }
    public static string RunProps(TextStyle s, string lang, double op, string tag = "a:rPr", Func<string, string>? link = null)
        => $"<{tag} lang=\"{lang}\" sz=\"{(int)Math.Clamp(Math.Round(s.Size * 100), 100, 400000)}\" b=\"{(s.Bold ? 1 : 0)}\" i=\"{(s.Italic ? 1 : 0)}\" u=\"{(s.Underline ? "sng" : "none")}\" strike=\"{(s.Strike ? "sngStrike" : "noStrike")}\" kern=\"0\" spc=\"{(int)Math.Round(s.Spacing * 100)}\" baseline=\"{s.Baseline * 1000}\" dirty=\"0\">{(s.Color.Alpha == 0 ? "<a:noFill/>" : Solid(s.Color, op))}{(s.Highlight is { } h ? $"<a:highlight>{Color(h with { Alpha = 100 })}</a:highlight>" : "")}{FontXml(s.Font)}{(s.Link != null && link != null ? $"<a:hlinkClick r:id=\"{link(s.Link)}\"/>" : "")}</{tag}>";
    public static string Paragraphs(TextBody b, string lang, double op, Func<string, string>? link = null, string? field = null)
    {
        var sb = new StringBuilder();
        foreach (var p in b.Paragraphs)
        {
            var al = p.Align switch { HAlign.Center => "ctr", HAlign.Right => "r", HAlign.Justify => "just", _ => "l" };
            sb.Append($"<a:p><a:pPr marL=\"{E(p.LeftMargin)}\" lvl=\"{Math.Clamp(p.Level, 0, 8)}\" indent=\"{-E(p.Indent)}\" algn=\"{al}\"><a:lnSpc><a:spcPct val=\"{(int)Math.Round(p.LineSpacing * 100000)}\"/></a:lnSpc><a:spcBef><a:spcPts val=\"{(int)Math.Round(p.SpaceBefore * 100)}\"/></a:spcBef><a:spcAft><a:spcPts val=\"{(int)Math.Round(p.SpaceAfter * 100)}\"/></a:spcAft>");
            if (p.Bullet != BulletKind.None && p.BulletColor is { } bc) sb.Append($"<a:buClr>{Color(bc)}</a:buClr>");
            sb.Append(p.Bullet switch { BulletKind.Char => $"<a:buFont typeface=\"Arial\"/><a:buChar char=\"{X(p.BulletChar)}\"/>", BulletKind.Number => $"<a:buFont typeface=\"+mj-lt\"/><a:buAutoNum type=\"arabicPeriod\" startAt=\"{Math.Max(1, p.StartAt)}\"/>", BulletKind.Letter => $"<a:buFont typeface=\"+mj-lt\"/><a:buAutoNum type=\"alphaLcParenR\" startAt=\"{Math.Max(1, p.StartAt)}\"/>", _ => "<a:buNone/>" }).Append("</a:pPr>");
            foreach (var r in p.Runs)
            {
                var rp = RunProps(r.Style, lang, op, link: link); if (field != null) { sb.Append($"<a:fld id=\"{{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}}\" type=\"{field}\">{rp}<a:t>{X(r.Text)}</a:t></a:fld>"); continue; }
                var parts = r.Text.Split('\v'); for (int i = 0; i < parts.Length; i++) { if (i > 0) sb.Append($"<a:br>{rp}</a:br>"); if (parts[i].Length > 0) sb.Append($"<a:r>{rp}<a:t>{X(parts[i])}</a:t></a:r>"); }
            }
            sb.Append(RunProps((p.Runs.Count > 0 ? p.Runs[^1].Style : p.EndStyle ?? new()) with { Highlight = null, Link = null }, lang, op, "a:endParaRPr")).Append("</a:p>");
        }
        return sb.ToString();
    }
    public static string BodyPr(TextBody b, double scale, string tag = "a:bodyPr")
    {
        var fit = b.AutoFit switch { AutoFitMode.Shrink => scale < .999 ? $"<a:normAutofit fontScale=\"{(int)(scale * 100000)}\" lnSpcReduction=\"{(int)(Math.Min(.2, (1 - scale) * .3) * 100000)}\"/>" : "<a:normAutofit/>", AutoFitMode.GrowBox => "<a:spAutoFit/>", _ => "<a:noAutofit/>" };
        return $"<{tag} vert=\"{(b.VertRotation == 90 ? "vert" : b.VertRotation == 270 ? "vert270" : "horz")}\" wrap=\"{(b.Wrap ? "square" : "none")}\" lIns=\"{E(b.InsetL)}\" tIns=\"{E(b.InsetT)}\" rIns=\"{E(b.InsetR)}\" bIns=\"{E(b.InsetB)}\" rtlCol=\"0\" anchor=\"{b.Anchor switch { VAlign.Middle => "ctr", VAlign.Bottom => "b", _ => "t" }}\">{fit}</{tag}>";
    }
}
