using SlideGenius.Core.Model;
using static SlideGenius.Core.Model.El;

namespace SlideGenius.Core.Diagrams;

public sealed record DiagramType(string Id, string Name, string Icon, string Hint, DiagramItem[] Sample, bool HasDetail = true, bool HasLevel = false, bool HasValue = false);

/// <summary>Düzenlenebilir diyagram ve infografik üretir. Sonuç gerçek şekil ve bağlantılardan oluşan bir gruptur.</summary>
public static class DiagramFactory
{
    static DiagramItem I(string t, string d = "", int l = 0, double v = 0) => new(t, d, l, v);
    public static readonly DiagramType[] Types =
    [
        new("flow", "Akış şeması", "workflow", "Karar noktaları için metnin sonuna ? koy", [I("Başla"), I("Talebi al"), I("Uygun mu?"), I("Onayla"), I("Bitir")], false),
        new("process", "Süreç diyagramı", "move-right", "Soldan sağa ilerleyen adımlar", [I("Araştır", "İhtiyacı ve kullanıcıyı anla"), I("Tasarla", "Çözümü taslağa dök"), I("Geliştir", "Çalışan ürünü çıkar"), I("Yayınla", "Ölç ve iyileştir")]),
        new("org", "Organizasyon şeması", "network", "Düzey 0 en üst; altındakiler bir artar", [I("Genel Müdür", "Yönetim"), I("Ürün", "Tasarım ve AR-GE", 1), I("Satış", "Bölge ekipleri", 1), I("Operasyon", "Destek", 1), I("Tasarım", "", 2), I("Yazılım", "", 2)], true, true),
        new("timeline", "Zaman çizelgesi", "milestone", "Metin tarih, açıklama olay", [I("Ocak", "Fikir ve ekip"), I("Mart", "İlk prototip"), I("Haziran", "Pilot müşteri"), I("Eylül", "Genel yayın"), I("Aralık", "10 bin kullanıcı")]),
        new("roadmap", "Yol haritası", "map", "Değer: çubuğun uzunluğu (dönem sayısı); düzey: başladığı dönem", [I("Keşif", "Kullanıcı görüşmeleri", 0, 1), I("Tasarım", "Arayüz ve marka", 1, 1), I("Geliştirme", "Çekirdek ürün", 1, 2), I("Yayın", "Pazarlama ve destek", 3, 1)], true, true, true),
        new("hierarchy", "Hiyerarşi (piramit)", "pyramid", "Üstten alta önem sırası", [I("Vizyon", "Neden varız"), I("Strateji", "Nasıl kazanırız"), I("Hedefler", "Neyi ölçeriz"), I("Görevler", "Bugün ne yaparız")]),
        new("compare", "Karşılaştırma kartları", "columns-2", "Her satır bir kart; açıklamada maddeleri / ile ayır", [I("Bugün", "Elle raporlama / Dağınık veri / Geç kararlar"), I("Yarın", "Otomatik rapor / Tek kaynak / Anlık karar")]),
        new("kpi", "KPI kartları", "gauge", "Metin gösterge adı, açıklama değer", [I("Gelir", "₺4,2 Mn"), I("Büyüme", "%38"), I("Müşteri", "1.240"), I("Memnuniyet", "9,1")]),
        new("progress", "İlerleme çubukları", "chart-bar", "Değer 0-100", [I("Tasarım", "", 0, 90), I("Yazılım", "", 0, 65), I("Test", "", 0, 40), I("Dokümantasyon", "", 0, 25)], false, false, true),
        new("infographic", "İnfografik blokları", "layout-grid", "Numaralı bilgi blokları", [I("Hızlı", "Dakikalar içinde hazır"), I("Esnek", "Her parça düzenlenir"), I("Yerel", "Veriler bilgisayarında"), I("Uyumlu", "PowerPoint ile açılır")]),
        new("cycle", "Döngü", "refresh-cw", "Dairesel tekrar eden adımlar", [I("Planla"), I("Uygula"), I("Ölç"), I("İyileştir")], false),
    ];
    public static DiagramType? Find(string id) => Types.FirstOrDefault(t => t.Id == id);
    static ColorRef A(int i) => "accent" + (i % 6 + 1);
    static ColorRef On(Theme t, ColorRef c) => ColorMath.Contrast(c.Resolve(t) & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? "#FFFFFF" : "#12151C";

    public static GroupElement Create(string id, IReadOnlyList<DiagramItem> items, Rect r, Theme th)
    {
        if (items.Count == 0) items = [new("Madde")];
        var l = id switch
        {
            "flow" => Flow(items, r, th), "process" => Process(items, r, th), "org" => Org(items, r, th), "timeline" => Timeline(items, r, th), "roadmap" => Roadmap(items, r, th),
            "hierarchy" => Pyramid(items, r, th), "compare" => Compare(items, r, th), "kpi" => Kpi(items, r, th), "progress" => Progress(items, r, th), "cycle" => Cycle(items, r, th), _ => Info(items, r, th)
        };
        var g = new GroupElement { Name = Find(id)?.Name ?? "Diyagram", Children = l, Diagram = id, Items = items.Select(Json.Clone).ToList() };
        foreach (var c in l.OfType<ConnectorElement>()) if (c.StartId != null)   // yaklaşık ilk konum; kesin konumu bağlantı motoru verir
            { var a = l.First(e => e.Id == c.StartId); var b = l.First(e => e.Id == c.EndId); c.SetPoints(a.Center, b.Center); }
        g.FitToChildren(); return g;
    }

    static List<SlideElement> Flow(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int per = it.Count <= 5 ? it.Count : (int)Math.Ceiling(it.Count / 2.0), rows = (it.Count + per - 1) / per;
        double cw = r.W / per, w = cw * .74, rh = r.H / rows, h = Math.Min(rh * .62, w * .62); ShapeElement? prev = null; int prow = 0;
        for (int i = 0; i < it.Count; i++)
        {
            int row = i / per, col = i % per; if (row % 2 == 1) col = per - 1 - col;
            bool dec = it[i].Text.TrimEnd().EndsWith('?'), end = i == 0 || i == it.Count - 1; var c = A(dec ? 2 : end ? 1 : 0); double hh = dec ? Math.Min(rh * .9, h * 1.45) : h, ww = dec ? w * 1.12 : w;
            var s = Shape(dec ? "flowChartDecision" : end ? "flowChartTerminator" : "roundRect", r.X + cw * col + (cw - ww) / 2, r.Y + rh * row + (rh - hh) / 2, ww, hh, Fill.Solid(c), null, dec || end ? null : 14000)
                .With(it[i].Text, St(Math.Clamp(w / 9.5, 10, 17), On(t, c), true), inset: 5);
            s.Text.AutoFit = AutoFitMode.Shrink;
            if (prev != null) l.Add(row != prow ? Connect(prev, 2, s, 0, ConnectorKind.Straight, "text2") : row % 2 == 0 ? Connect(prev, 3, s, 1, ConnectorKind.Straight, "text2") : Connect(prev, 1, s, 3, ConnectorKind.Straight, "text2"));
            l.Add(s); prev = s; prow = row;
        }
        return l;
    }
    static List<SlideElement> Process(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count; double ov = 10, w = (r.W + ov * (n - 1)) / n, h = Math.Min(r.H * .34, 84), y = r.Y + r.H * .16;
        for (int i = 0; i < n; i++)
        {
            double x = r.X + i * (w - ov); var c = A(i); double fs = Math.Clamp(w / 10, 11, 20);
            var s = Shape(i == 0 ? "homePlate" : "chevron", x, y, w, h, Fill.Solid(c), null, h > 0 ? 30000 : null).With(it[i].Text, St(fs, On(t, c), true), inset: i == 0 ? 6 : 4); s.Text.AutoFit = AutoFitMode.Shrink; l.Add(s);
            if (it[i].Detail.Length > 0) { var d = Text(it[i].Detail, x + 8, y + h + 14, w - 26, Math.Max(20, r.B - y - h - 14), St(Math.Clamp(w / 13, 11, 16), "text2"), line: 1.1, fit: AutoFitMode.Shrink); l.Add(d); }
        }
        return l;
    }
    static List<SlideElement> Org(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        int n = it.Count; var parent = new int[n]; var kids = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray(); int min = it.Min(i => i.Level);
        for (int i = 0; i < n; i++) { parent[i] = -1; for (int j = i - 1; j >= 0; j--) if (it[j].Level < it[i].Level) { parent[i] = j; kids[j].Add(i); break; } }
        var pos = new double[n]; double leaf = 0;
        void Lay(int i) { if (kids[i].Count == 0) { pos[i] = leaf++; return; } foreach (var k in kids[i]) Lay(k); pos[i] = (pos[kids[i][0]] + pos[kids[i][^1]]) / 2; }
        for (int i = 0; i < n; i++) if (parent[i] < 0) Lay(i);
        int depth = it.Max(i => i.Level) - min + 1; double cw = r.W / Math.Max(1, leaf), w = Math.Min(cw * .86, 190), rh = r.H / depth, h = Math.Min(rh * .6, 70);
        var l = new List<SlideElement>(); var box = new ShapeElement[n];
        for (int i = 0; i < n; i++)
        {
            int lv = it[i].Level - min; var c = lv == 0 ? A(0) : lv == 1 ? (ColorRef)"accent1+70" : "bg2"; var fg = lv == 0 ? On(t, c) : (ColorRef)(t.IsDark && lv == 1 ? "#12151C" : "text");
            var s = Box(r.X + cw * pos[i] + (cw - w) / 2, r.Y + rh * lv + (rh - h) / 2, w, h, c, 8, stroke: lv > 1 ? new Stroke("accent1+40", 1) : null);
            double fs = Math.Clamp(w / 10.5, 9, 16); s.With(it[i].Text, St(fs, fg, true)); s.Text.AutoFit = AutoFitMode.Shrink;
            if (it[i].Detail.Length > 0) s.Text.Paragraphs.Add(new() { Align = HAlign.Center, Runs = [new(it[i].Detail, St(Math.Max(8, fs * .74), fg))] });
            box[i] = s;
        }
        for (int i = 0; i < n; i++) if (parent[i] >= 0) { var c = Connect(box[parent[i]], 2, box[i], 0, ConnectorKind.Elbow, "text2", 1.5, ArrowHead.None); c.Vertical = true; l.Add(c); }
        l.AddRange(box); return l;
    }
    static List<SlideElement> Timeline(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count; double cw = r.W / n, y = r.Y + r.H / 2, fs = Math.Clamp(cw / 9, 11, 18);
        l.Add(Line(r.X, y, r.R, y, "accent1+40", 3));
        for (int i = 0; i < n; i++)
        {
            double cx = r.X + cw * (i + .5); bool up = i % 2 == 0; double stem = r.H * .13; var c = A(i);
            l.Add(Line(cx, y, cx, up ? y - stem : y + stem, c, 1.5));
            l.Add(Oval(cx - 9, y - 9, 18, 18, "bg", new Stroke(c, 4)));
            double bw = Math.Min(cw * 1.5, 230), bh = r.H / 2 - stem - 6, x = Math.Clamp(cx - bw / 2, r.X, Math.Max(r.X, r.R - bw));
            var tx = Text(it[i].Text, x, up ? r.Y : y + stem + 6, bw, bh, St(fs, c, true, "+h"), HAlign.Center, up ? VAlign.Bottom : VAlign.Top, fit: AutoFitMode.Shrink);
            if (it[i].Detail.Length > 0) tx.Text.Paragraphs.Add(new() { Align = HAlign.Center, Runs = [new(it[i].Detail, St(fs * .82, "text"))] });
            l.Add(tx);
        }
        return l;
    }
    static List<SlideElement> Roadmap(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); double per = Math.Max(1, it.Max(i => i.Level + Math.Max(1, i.Value))), lab = r.W * .2, pw = (r.W - lab) / per, head = Math.Min(30, r.H * .12), rh = (r.H - head) / it.Count;
        for (int p = 0; p < per; p++)
        {
            l.Add(Text($"Dönem {p + 1}", r.X + lab + p * pw, r.Y, pw, head, St(12, "text2", true), HAlign.Center, VAlign.Middle));
            l.Add(Line(r.X + lab + p * pw, r.Y + head, r.X + lab + p * pw, r.B, "text2@25", 1, dash: DashKind.Dash));
        }
        for (int i = 0; i < it.Count; i++)
        {
            double y = r.Y + head + i * rh, bh = Math.Min(rh * .66, 52); var c = A(i);
            l.Add(Text(it[i].Text, r.X, y, lab - 12, rh, St(15, "text", true), HAlign.Left, VAlign.Middle, fit: AutoFitMode.Shrink));
            var b = Box(r.X + lab + it[i].Level * pw + 3, y + (rh - bh) / 2, Math.Max(1, it[i].Value) * pw - 6, bh, c, bh / 2).With(it[i].Detail, St(13, On(t, c)), inset: 12); b.Text.AutoFit = AutoFitMode.Shrink; l.Add(b);
        }
        return l;
    }
    static List<SlideElement> Pyramid(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count; double gap = 5, h = (r.H - gap * (n - 1)) / n, pw = Math.Min(r.W * .55, r.H * 1.25), cx = r.X + pw / 2;
        for (int i = 0; i < n; i++)
        {
            double y = r.Y + i * (h + gap), wb = pw * (y + h - r.Y) / r.H, wt = pw * (y - r.Y) / r.H; var c = A(i);
            var s = Shape(i == 0 ? "triangle" : "trapezoid", cx - wb / 2, y, wb, h, Fill.Solid(c), null, i == 0 ? 50000 : Math.Round((wb - wt) / 2 / Math.Min(wb, h) * 100000));
            bool inside = i > 0; if (inside) { s.With(it[i].Text, St(Math.Clamp(h / 3.4, 11, 18), On(t, c), true)); s.Text.AutoFit = AutoFitMode.Shrink; }
            l.Add(s); double tx = r.X + pw + 22;
            l.Add(Line(cx + (wb + wt) / 4 + 5, y + h / 2, tx - 8, y + h / 2, "text2@45", 1, dash: DashKind.Dot));
            var d = Text(inside ? it[i].Detail : it[i].Text, tx, y, r.R - tx, h, St(Math.Clamp(h / 4, 11, 16), inside ? "text" : c, !inside), anchor: VAlign.Middle, fit: AutoFitMode.Shrink);
            if (!inside && it[i].Detail.Length > 0) d.Text.Paragraphs.Add(new() { Runs = [new(it[i].Detail, St(Math.Clamp(h / 4, 11, 16)))] });
            l.Add(d);
        }
        return l;
    }
    static List<SlideElement> Compare(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count; double gap = 18, w = (r.W - gap * (n - 1)) / n; int mx = it.Max(q => q.Detail.Split('/').Length); double cf = Math.Clamp(Math.Min(r.H / (mx + 2) / 2.3, w / 15), 13, 20), ch = Math.Min(r.H, 90 + mx * (cf * 1.3 + 12) + 20); r = r with { H = ch };
        for (int i = 0; i < n; i++)
        {
            double x = r.X + i * (w + gap); var c = A(i); l.Add(Box(x, r.Y, w, r.H, "bg2", 14)); l.Add(Box(x, r.Y, w, 6, c));
            l.Add(Text(it[i].Text, x + 22, r.Y + 24, w - 44, 32, St(22, c, true, "+h"), fit: AutoFitMode.Shrink));
            var b = Bullets(it[i].Detail.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).DefaultIfEmpty(""), x + 22, r.Y + 68, w - 44, r.H - 84, St(cf), c, 12, "✓", role: TextRole.None); b.Text.AutoFit = AutoFitMode.Shrink; l.Add(b);
        }
        return l;
    }
    static List<SlideElement> Kpi(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count, per = n <= 4 ? n : (n + 1) / 2, rows = (n + per - 1) / per; double gap = 16, w = (r.W - gap * (per - 1)) / per, h = Math.Min((r.H - gap * (rows - 1)) / rows, 170);
        for (int i = 0; i < n; i++)
        {
            double x = r.X + i % per * (w + gap), y = r.Y + i / per * (h + gap); var c = A(i); l.Add(Box(x, y, w, h, "bg2", 12)); l.Add(Box(x + 18, y + 20, 28, 5, c, 2.5));
            l.Add(Text(it[i].Detail, x + 18, y + h * .27, w - 30, h * .4, St(Math.Clamp(w / 5.2, 18, 40), "text", true, "+h"), anchor: VAlign.Middle, fit: AutoFitMode.Shrink));
            l.Add(Text(it[i].Text, x + 18, y + h * .7, w - 30, h * .22, St(Math.Clamp(w / 13, 11, 16), "text2"), fit: AutoFitMode.Shrink));
        }
        return l;
    }
    static List<SlideElement> Progress(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); double rh = r.H / it.Count, bh = Math.Min(14, rh * .28), fs = Math.Clamp(rh * .3, 11, 18);
        for (int i = 0; i < it.Count; i++)
        {
            double y = r.Y + i * rh, v = Math.Clamp(it[i].Value, 0, 100); var c = A(i);
            l.Add(Text(it[i].Text, r.X, y, r.W * .75, rh - bh - 6, St(fs, "text", true), anchor: VAlign.Bottom, fit: AutoFitMode.Shrink)); l.Add(Text($"%{v:0}", r.X + r.W * .75, y, r.W * .25, rh - bh - 6, St(fs, c, true), HAlign.Right, VAlign.Bottom));
            l.Add(Box(r.X, y + rh - bh - 2, r.W, bh, "text2@18", bh / 2)); if (v > 0) l.Add(Box(r.X, y + rh - bh - 2, Math.Max(bh, r.W * v / 100), bh, c, bh / 2));
        }
        return l;
    }
    static List<SlideElement> Info(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count, cols = n <= 3 ? n : n == 4 ? 2 : 3, rows = (n + cols - 1) / cols; double gap = 16, w = (r.W - gap * (cols - 1)) / cols, h = (r.H - gap * (rows - 1)) / rows;
        for (int i = 0; i < n; i++)
        {
            double x = r.X + i % cols * (w + gap), y = r.Y + i / cols * (h + gap), nw = Math.Min(w * .24, 64); var c = A(i);
            l.Add(Box(x, y, w, h, c.Slot + "+82", 0) is var b && t.IsDark ? Box(x, y, w, h, "bg2") : b);
            l.Add(Box(x, y, nw, h, c).With((i + 1).ToString("00"), St(Math.Clamp(nw / 2.6, 12, 24), On(t, c), true, "+h"), inset: 0));
            var tx = Text(it[i].Text, x + nw + 16, y + 6, w - nw - 28, h - 12, St(Math.Clamp(w / 15, 13, 20), t.IsDark ? "text" : "#12151C", true, "+h"), anchor: VAlign.Middle, fit: AutoFitMode.Shrink);
            if (it[i].Detail.Length > 0) tx.Text.Paragraphs.Add(new() { SpaceBefore = 3, Runs = [new(it[i].Detail, St(Math.Clamp(w / 20, 11, 15), t.IsDark ? "text2" : "#3A4152"))] });
            l.Add(tx);
        }
        return l;
    }
    static List<SlideElement> Cycle(IReadOnlyList<DiagramItem> it, Rect r, Theme t)
    {
        var l = new List<SlideElement>(); int n = it.Count; double d = Math.Min(r.W, r.H) * (n <= 4 ? .34 : .27), rad = (Math.Min(r.W, r.H) - d) / 2; var c0 = r.Center; var nodes = new List<ShapeElement>();
        for (int i = 0; i < n; i++)
        {
            double a = -Math.PI / 2 + 2 * Math.PI * i / n; var c = A(i); double kx = Math.Min(1.5, (r.W - d) / 2 / rad);
            var s = Oval(c0.X + Math.Cos(a) * rad * kx - d / 2, c0.Y + Math.Sin(a) * rad - d / 2, d, d, c).With(it[i].Text, St(Math.Clamp(d / 7.5, 10, 18), On(t, c), true)); s.Text.AutoFit = AutoFitMode.Shrink; nodes.Add(s);
        }
        if (n > 1) for (int i = 0; i < n; i++)
            {
                var a = nodes[i]; var b = nodes[(i + 1) % n]; if (n == 2 && i == 1) break;
                l.Add(Connect(a, Site(a.Center, b.Center), b, Site(b.Center, a.Center), ConnectorKind.Straight, "text2", 2));
            }
        l.AddRange(nodes); return l;
        // elips bağlantı noktaları: 0 üst, 1 sol üst, 2 sol, 3 sol alt, 4 alt, 5 sağ alt, 6 sağ, 7 sağ üst
        static int Site(Pt f, Pt to) { double g = Math.Atan2(to.Y - f.Y, to.X - f.X) * 180 / Math.PI; int k = (int)Math.Round(ElementOps.Norm(g) / 45) % 8; return new[] { 6, 5, 4, 3, 2, 1, 0, 7 }[k]; }
    }
}
