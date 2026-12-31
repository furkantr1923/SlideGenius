using System.Collections.Concurrent;
using System.Globalization;
using System.Xml.Linq;
using SkiaSharp;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

public sealed class ShapeGeometry
{
    /// <summary>Mode: norm, none, lighten, lightenLess, darken, darkenLess.</summary>
    public List<(SKPath Path, string Mode, bool Stroke)> Parts { get; } = [];
    public Rect TextRect { get; set; }
    public List<(Pt P, double Angle)> Sites { get; } = [];
    SKPath? _all;
    public SKPath Outline { get { if (_all != null) return _all; var p = new SKPath(); foreach (var x in Parts) if (x.Mode != "none") p.AddPath(x.Path); if (p.IsEmpty) foreach (var x in Parts) p.AddPath(x.Path); return _all = p; } }
}

/// <summary>
/// PowerPoint'in 187 hazır şeklini ECMA-376 formül tanımlarından üretir.
/// Ayar tutamaçları, metin alanı ve bağlantı noktaları PowerPoint ile aynı formüllerden gelir.
/// </summary>
public static class PresetShapes
{
    sealed class Def { public List<(string N, string[] F)> Adj = [], Gd = []; public string[]? Rect; public List<(string Ang, string X, string Y)> Cxn = []; public List<PathDef> Paths = []; }
    sealed record PathDef(double W, double H, string Fill, bool Stroke, List<(string Op, string[] A)> Ops);
    static readonly Lazy<Dictionary<string, XElement>> Xml = new(() =>
    {
        using var s = typeof(PresetShapes).Assembly.GetManifestResourceStream("presets.xml")!;
        return XDocument.Load(s).Root!.Elements().ToDictionary(e => e.Name.LocalName);
    });
    static readonly ConcurrentDictionary<string, Def?> Defs = new();
    public static IEnumerable<string> Names => Xml.Value.Keys;
    public static bool Exists(string n) => Xml.Value.ContainsKey(n);

    static Def? Load(string name) => Defs.GetOrAdd(name, n =>
    {
        if (!Xml.Value.TryGetValue(n, out var x)) return null;
        return Parse(x);
    });
    static Def Parse(XElement x)
    {
        XNamespace ns = x.Elements().FirstOrDefault()?.Name.Namespace ?? XNamespace.None; var d = new Def();
        static string[] F(XElement g) => ((string?)g.Attribute("fmla") ?? "val 0").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var g in x.Element(ns + "avLst")?.Elements() ?? []) d.Adj.Add(((string)g.Attribute("name")!, F(g)));
        foreach (var g in x.Element(ns + "gdLst")?.Elements() ?? []) d.Gd.Add(((string)g.Attribute("name")!, F(g)));
        if (x.Element(ns + "rect") is { } r) d.Rect = [(string?)r.Attribute("l") ?? "l", (string?)r.Attribute("t") ?? "t", (string?)r.Attribute("r") ?? "r", (string?)r.Attribute("b") ?? "b"];
        foreach (var c in x.Element(ns + "cxnLst")?.Elements() ?? []) { var p = c.Elements().First(); d.Cxn.Add(((string?)c.Attribute("ang") ?? "0", (string)p.Attribute("x")!, (string)p.Attribute("y")!)); }
        foreach (var p in x.Element(ns + "pathLst")?.Elements() ?? [])
        {
            var ops = new List<(string, string[])>();
            foreach (var o in p.Elements())
                ops.Add((o.Name.LocalName, o.Name.LocalName == "arcTo" ? [(string)o.Attribute("wR")!, (string)o.Attribute("hR")!, (string)o.Attribute("stAng")!, (string)o.Attribute("swAng")!]
                    : o.Elements().SelectMany(q => new[] { (string)q.Attribute("x")!, (string)q.Attribute("y")! }).ToArray()));
            d.Paths.Add(new((double?)p.Attribute("w") ?? 0, (double?)p.Attribute("h") ?? 0, (string?)p.Attribute("fill") ?? "norm", ((string?)p.Attribute("stroke") ?? "true") is not ("false" or "0"), ops));
        }
        return d;
    }

    public static Dictionary<string, double> DefaultAdjust(string name)
    {
        var r = new Dictionary<string, double>(); if (Load(name) is { } d) foreach (var (n, f) in d.Adj) r[n] = double.Parse(f[1], CultureInfo.InvariantCulture); return r;
    }

    public static ShapeGeometry Build(string name, double w, double h, IReadOnlyDictionary<string, double>? adj = null) => Eval(Load(name) ?? Load("rect")!, w, h, adj);
    /// <summary>PPTX içindeki custGeom tanımını değerlendirir.</summary>
    public static ShapeGeometry BuildCustom(XElement custGeom, double w, double h) => Eval(Parse(custGeom), w, h, null);

    static ShapeGeometry Eval(Def d, double w, double h, IReadOnlyDictionary<string, double>? adj)
    {
        double ss = Math.Min(w, h), ls = Math.Max(w, h);
        var v = new Dictionary<string, double>(64)
        {
            ["l"] = 0, ["t"] = 0, ["r"] = w, ["b"] = h, ["w"] = w, ["h"] = h, ["hc"] = w / 2, ["vc"] = h / 2, ["ss"] = ss, ["ls"] = ls,
            ["cd2"] = 10800000, ["cd4"] = 5400000, ["cd8"] = 2700000, ["3cd4"] = 16200000, ["3cd8"] = 8100000, ["5cd8"] = 13500000, ["7cd8"] = 18900000
        };
        foreach (var n in new[] { 2, 3, 4, 5, 6, 8, 10, 12, 16, 32 }) { v["wd" + n] = w / n; v["hd" + n] = h / n; v["ssd" + n] = ss / n; }
        double N(string s) => v.TryGetValue(s, out var x) ? x : double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? x : 0;
        const double RAD = Math.PI / 10800000;
        double E(string[] f)
        {
            double a = f.Length > 1 ? N(f[1]) : 0, b = f.Length > 2 ? N(f[2]) : 0, c = f.Length > 3 ? N(f[3]) : 0;
            double x = f[0] switch
            {
                "val" => a, "*/" => c == 0 ? 0 : a * b / c, "+-" => a + b - c, "+/" => c == 0 ? 0 : (a + b) / c, "?:" => a > 0 ? b : c, "abs" => Math.Abs(a),
                "at2" => Math.Atan2(b, a) / RAD, "cat2" => a * Math.Cos(Math.Atan2(c, b)), "sat2" => a * Math.Sin(Math.Atan2(c, b)), "cos" => a * Math.Cos(b * RAD), "sin" => a * Math.Sin(b * RAD), "tan" => a * Math.Tan(b * RAD),
                "max" => Math.Max(a, b), "min" => Math.Min(a, b), "mod" => Math.Sqrt(a * a + b * b + c * c), "pin" => b < a ? a : b > c ? c : b, "sqrt" => Math.Sqrt(Math.Max(0, a)), _ => 0
            };
            return double.IsFinite(x) ? x : 0;
        }
        foreach (var (n, f) in d.Adj) v[n] = adj != null && adj.TryGetValue(n, out var o) ? o : E(f);
        if (adj != null && d.Adj.Count == 1 && !adj.ContainsKey(d.Adj[0].N) && adj.TryGetValue("adj", out var single)) v[d.Adj[0].N] = single;
        foreach (var (n, f) in d.Gd) v[n] = E(f);
        var g = new ShapeGeometry();
        foreach (var p in d.Paths)
        {
            double sx = p.W > 0 ? w / p.W : 1, sy = p.H > 0 ? h / p.H : 1; var k = new SKPath(); double cx = 0, cy = 0, mx = 0, my = 0;
            float X(string s) => (float)(N(s) * sx); float Y(string s) => (float)(N(s) * sy);
            foreach (var (op, a) in p.Ops)
                switch (op)
                {
                    case "moveTo": k.MoveTo(X(a[0]), Y(a[1])); mx = cx = N(a[0]) * sx; my = cy = N(a[1]) * sy; break;
                    case "lnTo": k.LineTo(X(a[0]), Y(a[1])); cx = N(a[0]) * sx; cy = N(a[1]) * sy; break;
                    case "quadBezTo": k.QuadTo(X(a[0]), Y(a[1]), X(a[2]), Y(a[3])); cx = N(a[2]) * sx; cy = N(a[3]) * sy; break;
                    case "cubicBezTo": k.CubicTo(X(a[0]), Y(a[1]), X(a[2]), Y(a[3]), X(a[4]), Y(a[5])); cx = N(a[4]) * sx; cy = N(a[5]) * sy; break;
                    case "close": k.Close(); cx = mx; cy = my; break;
                    case "arcTo":
                        double rw = N(a[0]) * sx, rh = N(a[1]) * sy, st = N(a[2]) * RAD, sw = N(a[3]) * RAD; if (rw <= 0 || rh <= 0) break;
                        double t0 = Par(st, rw, rh), t1 = Par(st + sw, rw, rh); double sweep = Math.Abs(sw) >= 2 * Math.PI - 1e-6 ? Math.Sign(sw) * 2 * Math.PI : t1 - t0;
                        double ox = cx - rw * Math.Cos(t0), oy = cy - rh * Math.Sin(t0); var oval = new SKRect((float)(ox - rw), (float)(oy - rh), (float)(ox + rw), (float)(oy + rh));
                        float A0 = (float)(t0 * 180 / Math.PI), S = (float)(sweep * 180 / Math.PI);
                        if (Math.Abs(S) >= 359.99f) { k.ArcTo(oval, A0, S / 2, false); k.ArcTo(oval, A0 + S / 2, S / 2, false); } else k.ArcTo(oval, A0, S, false);
                        cx = ox + rw * Math.Cos(t0 + sweep); cy = oy + rh * Math.Sin(t0 + sweep); break;
                }
            g.Parts.Add((k, p.Fill, p.Stroke));
        }
        if (d.Rect is { } r) { double L = N(r[0]), T = N(r[1]); g.TextRect = new(L, T, Math.Max(0, N(r[2]) - L), Math.Max(0, N(r[3]) - T)); } else g.TextRect = new(0, 0, w, h);
        foreach (var (ang, x, y) in d.Cxn) g.Sites.Add((new(N(x), N(y)), N(ang) / 60000));
        return g;
        // OOXML görünen açı kullanır; elips parametresine çevrilir (tur sayısı korunur)
        static double Par(double a, double rw, double rh)
        {
            double turns = Math.Floor((a + Math.PI) / (2 * Math.PI)); double p = Math.Atan2(rw * Math.Sin(a), rh * Math.Cos(a)); double b = a - turns * 2 * Math.PI;
            if (p - b > Math.PI) p -= 2 * Math.PI; else if (b - p > Math.PI) p += 2 * Math.PI; return p + turns * 2 * Math.PI;
        }
    }
}

/// <summary>Araç çubuğunda gösterilen şekil kategorileri.</summary>
public static class ShapeCatalog
{
    public static readonly (string Category, (string Geo, string Name)[] Items)[] All =
    [
        ("Temel", [("rect", "Dikdörtgen"), ("roundRect", "Yuvarlatılmış dikdörtgen"), ("ellipse", "Daire / oval"), ("triangle", "Üçgen"), ("rtTriangle", "Dik üçgen"), ("parallelogram", "Paralelkenar"), ("trapezoid", "Yamuk"), ("diamond", "Eşkenar dörtgen"), ("pentagon", "Beşgen"), ("hexagon", "Altıgen"), ("octagon", "Sekizgen"), ("decagon", "Ongen"), ("donut", "Halka"), ("frame", "Çerçeve"), ("halfFrame", "Yarım çerçeve"), ("corner", "Köşe"), ("diagStripe", "Çapraz şerit"), ("plus", "Artı"), ("heart", "Kalp"), ("cloud", "Bulut"), ("sun", "Güneş"), ("moon", "Ay"), ("lightningBolt", "Şimşek"), ("teardrop", "Damla"), ("pie", "Dilim"), ("chord", "Kiriş"), ("blockArc", "Kalın yay"), ("arc", "Yay"), ("cube", "Küp"), ("can", "Silindir"), ("bevel", "Kabartma"), ("foldedCorner", "Kıvrık köşe"), ("smileyFace", "Gülen yüz"), ("noSmoking", "Yasak"), ("plaque", "Plaka"), ("snip1Rect", "Kesik köşe"), ("snip2DiagRect", "Çapraz kesik"), ("round2SameRect", "Üstü yuvarlak"), ("round1Rect", "Tek köşe yuvarlak"), ("round2DiagRect", "Çapraz yuvarlak"), ("wave", "Dalga"), ("gear6", "Dişli 6"), ("gear9", "Dişli 9"), ("funnel", "Huni")]),
        ("Oklar", [("rightArrow", "Sağ ok"), ("leftArrow", "Sol ok"), ("upArrow", "Yukarı ok"), ("downArrow", "Aşağı ok"), ("leftRightArrow", "Çift yönlü ok"), ("upDownArrow", "Dikey çift ok"), ("quadArrow", "Dört yönlü ok"), ("bentArrow", "Kıvrık ok"), ("uturnArrow", "U dönüşü"), ("curvedRightArrow", "Kavisli ok"), ("curvedDownArrow", "Kavisli aşağı ok"), ("circularArrow", "Dairesel ok"), ("notchedRightArrow", "Çentikli ok"), ("stripedRightArrow", "Çizgili ok"), ("homePlate", "Ok kutu"), ("chevron", "Köşeli ayraç"), ("swooshArrow", "Kıvrımlı ok"), ("rightArrowCallout", "Oklu kutu")]),
        ("Konuşma balonları", [("wedgeRectCallout", "Köşeli balon"), ("wedgeRoundRectCallout", "Yuvarlak balon"), ("wedgeEllipseCallout", "Oval balon"), ("cloudCallout", "Düşünce balonu"), ("borderCallout1", "Çizgili not"), ("accentCallout1", "Vurgulu not")]),
        ("Yıldız ve bant", [("star4", "4 köşeli yıldız"), ("star5", "5 köşeli yıldız"), ("star6", "6 köşeli yıldız"), ("star8", "8 köşeli yıldız"), ("star12", "12 köşeli yıldız"), ("star24", "24 köşeli yıldız"), ("irregularSeal1", "Patlama 1"), ("irregularSeal2", "Patlama 2"), ("ribbon", "Şerit"), ("ribbon2", "Şerit yukarı"), ("ellipseRibbon", "Kavisli şerit"), ("verticalScroll", "Dikey parşömen"), ("horizontalScroll", "Yatay parşömen")]),
        ("Diyagram", [("flowChartProcess", "İşlem"), ("flowChartDecision", "Karar"), ("flowChartTerminator", "Başlangıç / bitiş"), ("flowChartInputOutput", "Veri"), ("flowChartDocument", "Belge"), ("flowChartMultidocument", "Belgeler"), ("flowChartPredefinedProcess", "Alt süreç"), ("flowChartPreparation", "Hazırlık"), ("flowChartManualInput", "Elle giriş"), ("flowChartManualOperation", "Elle işlem"), ("flowChartConnector", "Bağlayıcı"), ("flowChartOffpageConnector", "Sayfa dışı bağlayıcı"), ("flowChartDelay", "Gecikme"), ("flowChartMagneticDisk", "Veritabanı"), ("flowChartDisplay", "Ekran"), ("flowChartMerge", "Birleştir"), ("leftBrace", "Sol süslü ayraç"), ("rightBrace", "Sağ süslü ayraç"), ("bracketPair", "Köşeli ayraç çifti")]),
        ("Matematik", [("mathPlus", "Artı"), ("mathMinus", "Eksi"), ("mathMultiply", "Çarpı"), ("mathDivide", "Bölü"), ("mathEqual", "Eşittir"), ("mathNotEqual", "Eşit değil")]),
    ];
    public static string NameOf(string geo) => All.SelectMany(c => c.Items).FirstOrDefault(i => i.Geo == geo).Name ?? geo;
}
