namespace SlideGenius.Core.Model;

/// <summary>Bağlantı noktalarını veren geometri kaynağı (çizim katmanı uygular).</summary>
public interface IShapeSites { IReadOnlyList<(Pt P, double Angle)> SitesOf(SlideElement e); }

/// <summary>Nesne listeleri üzerinde saf işlemler: gruplama, katman, hizalama, tablo, bağlantı.</summary>
public static class ElementOps
{
    public static void FreshIds(List<SlideElement> els, List<ElementAnimation>? anims = null)
    {
        var map = new Dictionary<string, string>();
        foreach (var e in els)
        {
            var before = e.SelfAndDescendants().Select(x => x.Id).ToList();
            e.FreshIds();
            foreach (var (o, n) in before.Zip(e.SelfAndDescendants().Select(x => x.Id))) map[o] = n;
        }
        foreach (var c in els.OfType<ConnectorElement>())
        {
            c.StartId = c.StartId != null ? map.GetValueOrDefault(c.StartId) : null;
            c.EndId = c.EndId != null ? map.GetValueOrDefault(c.EndId) : null;
        }
        if (anims != null) { foreach (var a in anims) if (map.TryGetValue(a.TargetId, out var n)) a.TargetId = n; }
    }

    public static GroupElement? Group(Slide s, IReadOnlyCollection<string> ids)
    {
        var els = s.Elements.Where(e => ids.Contains(e.Id)).ToList();
        if (els.Count < 2) return null;
        int at = s.Elements.IndexOf(els[^1]) - els.Count + 1;
        foreach (var e in els) s.Elements.Remove(e);
        var g = new GroupElement { Name = "Grup", Children = els }; g.FitToChildren();
        s.Elements.Insert(Math.Clamp(at, 0, s.Elements.Count), g);
        return g;
    }
    public static List<SlideElement> Ungroup(Slide s, string groupId)
    {
        int i = s.Elements.FindIndex(e => e.Id == groupId);
        if (i < 0 || s.Elements[i] is not GroupElement g) return [];
        s.Elements.RemoveAt(i);
        foreach (var c in g.Children)
        {
            if (g.Rotation != 0)
            {
                var n = c.Center.RotateAround(g.Center, g.Rotation); c.Move(n.X - c.Center.X, n.Y - c.Center.Y);
                c.Rotation = Norm(c.Rotation + g.Rotation);
            }
            c.Opacity = c.Opacity * g.Opacity / 100;
        }
        s.Elements.InsertRange(i, g.Children);
        s.Animations.RemoveAll(a => a.TargetId == groupId);
        return g.Children;
    }
    public static double Norm(double d) { d %= 360; return d < 0 ? d + 360 : d; }

    public enum ZMove { Front, Forward, Backward, Back }
    public static void Reorder(Slide s, IReadOnlyCollection<string> ids, ZMove m)
    {
        var l = s.Elements; var sel = l.Where(e => ids.Contains(e.Id)).ToList();
        if (sel.Count == 0) return;
        switch (m)
        {
            case ZMove.Front: l.RemoveAll(sel.Contains); l.AddRange(sel); break;
            case ZMove.Back: l.RemoveAll(sel.Contains); l.InsertRange(0, sel); break;
            case ZMove.Forward:
                for (int i = l.Count - 2; i >= 0; i--) if (sel.Contains(l[i]) && !sel.Contains(l[i + 1])) (l[i], l[i + 1]) = (l[i + 1], l[i]);
                break;
            case ZMove.Backward:
                for (int i = 1; i < l.Count; i++) if (sel.Contains(l[i]) && !sel.Contains(l[i - 1])) (l[i], l[i - 1]) = (l[i - 1], l[i]);
                break;
        }
    }

    public enum AlignMode { Left, CenterH, Right, Top, MiddleV, Bottom, DistributeH, DistributeV }
    public static void Align(IReadOnlyList<SlideElement> els, AlignMode m, Rect slide)
    {
        if (els.Count == 0) return;
        var b = els.Select(e => e.VisualBounds()).ToList();
        var box = els.Count == 1 ? slide : b.Aggregate((x, y) => x.Union(y));
        if (m is AlignMode.DistributeH or AlignMode.DistributeV)
        {
            if (els.Count < 3) return;
            bool h = m == AlignMode.DistributeH;
            var ord = els.Zip(b).OrderBy(t => h ? t.Second.X : t.Second.Y).ToList();
            double total = ord.Sum(t => h ? t.Second.W : t.Second.H), gap = ((h ? box.W : box.H) - total) / (els.Count - 1), p = h ? box.X : box.Y;
            foreach (var (e, r) in ord) { if (h) e.Move(p - r.X, 0); else e.Move(0, p - r.Y); p += (h ? r.W : r.H) + gap; }
            return;
        }
        for (int i = 0; i < els.Count; i++)
        {
            var r = b[i];
            var (dx, dy) = m switch
            {
                AlignMode.Left => (box.X - r.X, 0d), AlignMode.CenterH => (box.Center.X - r.Center.X, 0), AlignMode.Right => (box.R - r.R, 0),
                AlignMode.Top => (0, box.Y - r.Y), AlignMode.MiddleV => (0, box.Center.Y - r.Center.Y), _ => (0, box.B - r.B)
            };
            els[i].Move(dx, dy);
        }
    }

    /// <summary>Uçları nesneye bağlı çizgileri nesnelerin yeni konumuna göre günceller.</summary>
    public static bool UpdateConnectors(Slide s, IShapeSites sites)
    {
        bool any = false; var all = s.AllElements().ToList(); Dictionary<string, SlideElement>? map = null;
        foreach (var c in all.OfType<ConnectorElement>())
        {
            if (c.StartId == null && c.EndId == null) continue;
            map ??= all.ToDictionary(e => e.Id);
            Pt a = c.Start, b = c.End; double? angA = null, angB = null;
            if (c.StartId != null) { if (map.TryGetValue(c.StartId, out var e)) { var l = sites.SitesOf(e); if (l.Count > 0) { var t = l[Math.Min(c.StartSite, l.Count - 1)]; a = t.P; angA = t.Angle; } } else c.StartId = null; }
            if (c.EndId != null) { if (map.TryGetValue(c.EndId, out var e)) { var l = sites.SitesOf(e); if (l.Count > 0) { var t = l[Math.Min(c.EndSite, l.Count - 1)]; b = t.P; angB = t.Angle; } } else c.EndId = null; }
            if (c.Kind != ConnectorKind.Straight && (angA ?? angB) is { } ang) c.Vertical = Math.Abs(Math.Sin(ang * Math.PI / 180)) > .7;
            if (a.Dist(c.Start) > .01 || b.Dist(c.End) > .01) { c.SetPoints(a, b); any = true; }
        }
        return any;
    }

    // ---- tablo ----
    public static TableElement CreateTable(int rows, int cols, Rect r, double fontSize = 14)
    {
        var t = new TableElement { Name = "Tablo", X = r.X, Y = r.Y, W = r.W, H = r.H };
        for (int c = 0; c < cols; c++) t.ColWidths.Add(r.W / cols);
        for (int i = 0; i < rows; i++) { t.RowHeights.Add(r.H / rows); t.Cells.Add(Enumerable.Range(0, cols).Select(_ => NewCell(fontSize)).ToList()); }
        return t;
    }
    public static TableElement CreateTable(IReadOnlyList<IReadOnlyList<string>> data, Rect r, double fontSize = 14)
    {
        int cols = Math.Max(1, data.Max(x => x.Count)); var t = CreateTable(data.Count, cols, r, fontSize);
        for (int i = 0; i < data.Count; i++) for (int c = 0; c < data[i].Count; c++) t.Cells[i][c].Text.SetPlainText(data[i][c]);
        return t;
    }
    public static TableCell NewCell(double size = 14)
    {
        var c = new TableCell(); c.Text.Paragraphs[0].EndStyle = new TextStyle { Size = size }; return c;
    }
    static TableCell Like(TableCell src) { var c = new TableCell { Fill = src.Fill?.Clone() }; var p = src.Text.Paragraphs[0].CloneEmpty(); p.EndStyle = src.Text.Paragraphs[0].FirstStyle; c.Text.Paragraphs = [p]; return c; }
    public static void InsertRow(TableElement t, int at)
    {
        int src = Math.Clamp(at - 1, 0, t.Rows - 1); if (at == 1 && t.HeaderRow && t.Rows > 1) src = 1;
        var row = Enumerable.Range(0, t.Cols).Select(c => Like(t.Cells[src][c])).ToList();
        for (int c = 0; c < t.Cols; c++)
            for (int r = 0; r < at; r++) { var m = t.Cells[r][c]; if (!m.Merged && m.RowSpan > 1 && r + m.RowSpan > at) { m.RowSpan++; for (int k = 0; k < m.ColSpan; k++) row[c + k].Merged = true; } }
        t.Cells.Insert(at, row); t.RowHeights.Insert(at, t.RowHeights[src]); t.SyncSize();
    }
    public static void InsertCol(TableElement t, int at)
    {
        int src = Math.Clamp(at - 1, 0, t.Cols - 1);
        for (int r = 0; r < t.Rows; r++) t.Cells[r].Insert(at, Like(t.Cells[r][src]));
        for (int r = 0; r < t.Rows; r++)
            for (int c = 0; c < at; c++) { var m = t.Cells[r][c]; if (!m.Merged && m.ColSpan > 1 && c + m.ColSpan > at) { m.ColSpan++; for (int k = 0; k < m.RowSpan; k++) t.Cells[r + k][at].Merged = true; } }
        double total = t.ColWidths.Sum(), w = t.ColWidths[src]; t.ColWidths.Insert(at, w);
        double k2 = total / t.ColWidths.Sum(); for (int i = 0; i < t.Cols; i++) t.ColWidths[i] *= k2;
        t.SyncSize();
    }
    public static void DeleteRow(TableElement t, int at)
    {
        if (t.Rows <= 1) return;
        SplitCrossing(t, (r, c, m) => r <= at && r + m.RowSpan > at && m.RowSpan > 1);
        t.Cells.RemoveAt(at); t.RowHeights.RemoveAt(at); t.SyncSize();
    }
    public static void DeleteCol(TableElement t, int at)
    {
        if (t.Cols <= 1) return;
        SplitCrossing(t, (r, c, m) => c <= at && c + m.ColSpan > at && m.ColSpan > 1);
        foreach (var r in t.Cells) r.RemoveAt(at); t.ColWidths.RemoveAt(at); t.SyncSize();
    }
    static void SplitCrossing(TableElement t, Func<int, int, TableCell, bool> f)
    {
        for (int r = 0; r < t.Rows; r++) for (int c = 0; c < t.Cols; c++) if (!t.Cells[r][c].Merged && f(r, c, t.Cells[r][c])) SplitCell(t, r, c);
    }
    public static bool MergeCells(TableElement t, int r1, int c1, int r2, int c2)
    {
        if (r1 > r2) (r1, r2) = (r2, r1); if (c1 > c2) (c1, c2) = (c2, c1);
        // seçim başka birleşimleri yarıdan kesiyorsa alanı genişlet
        for (bool again = true; again;)
        {
            again = false;
            for (int r = 0; r < t.Rows; r++) for (int c = 0; c < t.Cols; c++)
                {
                    var m = t.Cells[r][c]; if (m.Merged || (m.RowSpan == 1 && m.ColSpan == 1)) continue;
                    int er = r + m.RowSpan - 1, ec = c + m.ColSpan - 1;
                    if (r > r2 || er < r1 || c > c2 || ec < c1) continue;
                    if (r < r1) { r1 = r; again = true; } if (er > r2) { r2 = er; again = true; }
                    if (c < c1) { c1 = c; again = true; } if (ec > c2) { c2 = ec; again = true; }
                }
        }
        if (r1 == r2 && c1 == c2) return false;
        var head = t.Cells[r1][c1]; var texts = new List<string>();
        for (int r = r1; r <= r2; r++) for (int c = c1; c <= c2; c++)
            {
                var m = t.Cells[r][c]; if (!m.Merged && !m.Text.IsEmpty) texts.Add(m.Text.PlainText);
                if (m != head) { m.Merged = true; m.RowSpan = m.ColSpan = 1; m.Text.SetPlainText(""); }
            }
        if (texts.Count > 1) head.Text.SetPlainText(string.Join("\n", texts));
        head.Merged = false; head.RowSpan = r2 - r1 + 1; head.ColSpan = c2 - c1 + 1;
        return true;
    }
    public static void SplitCell(TableElement t, int r, int c)
    {
        var m = t.Cells[r][c]; if (m.Merged) return;
        for (int i = r; i < r + m.RowSpan; i++) for (int j = c; j < c + m.ColSpan; j++) t.Cells[i][j].Merged = false;
        m.RowSpan = m.ColSpan = 1;
    }

    /// <summary>Slayt boyutunu değiştirir; içerik sığacak şekilde ölçeklenir.</summary>
    public static void ResizeSlides(Presentation p, double w, double h, bool scale)
    {
        double k = scale ? Math.Min(w / p.Width, h / p.Height) : 1, ox = (w - p.Width * k) / 2, oy = (h - p.Height * k) / 2;
        foreach (var s in p.Slides)
            foreach (var e in s.Elements)
            {
                bool full = e.X <= .5 && e.X + e.W >= p.Width - .5;      // tam genişlik öğeler kenara kadar uzar
                bool tall = e.Y <= .5 && e.Y + e.H >= p.Height - .5;
                var r = new Rect(full && scale ? 0 : e.X * k + ox, tall && scale ? 0 : e.Y * k + oy, full && scale ? w : e.W * k, tall && scale ? h : e.H * k);
                e.SetBounds(r); if (k != 1) e.ScaleContent(k);
            }
        p.Width = w; p.Height = h;
    }

    /// <summary>Slaytı siler; bölüm başlangıcı ise bölüm adını sonraki slayta taşır.</summary>
    public static void RemoveSlide(Presentation p, string id)
    {
        int i = p.Slides.FindIndex(s => s.Id == id); if (i < 0) return;
        KeepSection(p, i); p.Slides.RemoveAt(i);
    }
    static void KeepSection(Presentation p, int i)
    {
        var s = p.Slides[i];
        if (s.SectionStart != null && i + 1 < p.Slides.Count && p.Slides[i + 1].SectionStart == null) { p.Slides[i + 1].SectionStart = s.SectionStart; }
        s.SectionStart = null;
    }
    /// <summary>Seçili slaytları verilen konumun önüne taşır.</summary>
    public static void MoveSlides(Presentation p, IReadOnlyCollection<string> ids, int target)
    {
        var sel = p.Slides.Where(s => ids.Contains(s.Id)).ToList(); if (sel.Count == 0) return;
        bool wholeSectionHead = false;
        if (target == 0 && p.Slides[0].SectionStart != null && !sel.Contains(p.Slides[0])) wholeSectionHead = true;
        int before = p.Slides.Take(target).Count(s => sel.Contains(s));
        foreach (var s in sel.Where(s => s.SectionStart != null)) { int i = p.Slides.IndexOf(s); int j = i + 1; while (j < p.Slides.Count && sel.Contains(p.Slides[j])) j++; if (j < p.Slides.Count && p.Slides[j].SectionStart == null) { p.Slides[j].SectionStart = s.SectionStart; s.SectionStart = null; } }
        p.Slides.RemoveAll(sel.Contains);
        int at = Math.Clamp(target - before, 0, p.Slides.Count);
        if (wholeSectionHead) { sel[0].SectionStart ??= p.Slides[0].SectionStart; p.Slides[0].SectionStart = null; }
        p.Slides.InsertRange(at, sel);
    }
}
