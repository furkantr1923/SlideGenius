namespace SlideGenius.Core.Model;

/// <summary>Kısa nesne üreticileri; diyagramlar, şablonlar, yerleşimler ve testler kullanır.</summary>
public static class El
{
    public static TextStyle St(double size, ColorRef? color = null, bool bold = false, string font = "+b", bool italic = false, double spacing = 0)
        => new() { Size = size, Color = color ?? "text", Bold = bold, Font = font, Italic = italic, Spacing = spacing };

    public static ShapeElement Text(string t, double x, double y, double w, double h, TextStyle st, HAlign align = HAlign.Left, VAlign anchor = VAlign.Top,
        TextRole role = TextRole.None, double line = 1, double after = 0, AutoFitMode fit = AutoFitMode.None, string? prompt = null)
    {
        var b = TextBody.From(t, st, align, anchor); b.InsetL = b.InsetR = b.InsetT = b.InsetB = 0; b.AutoFit = fit;
        foreach (var p in b.Paragraphs) { p.LineSpacing = line; p.SpaceAfter = after; }
        return new() { X = x, Y = y, W = w, H = h, IsTextBox = true, Text = b, Role = role, Name = role switch { TextRole.Title => "Başlık", TextRole.Subtitle => "Alt başlık", TextRole.Body => "Gövde", _ => "Metin" }, Prompt = prompt };
    }
    public static ShapeElement Shape(string geo, double x, double y, double w, double h, Fill? fill = null, Stroke? stroke = null, double? adj = null, Shadow? shadow = null)
        => new() { Geometry = geo, X = x, Y = y, W = w, H = h, Fill = fill ?? Fill.None, Stroke = stroke, Name = "Şekil", Adjust = adj is { } a ? new() { ["adj"] = a } : null, Shadow = shadow };
    public static ShapeElement Box(double x, double y, double w, double h, ColorRef color, double radius = 0, Shadow? shadow = null, Stroke? stroke = null)
        => Shape(radius > 0 ? "roundRect" : "rect", x, y, w, h, Fill.Solid(color), stroke, radius > 0 ? Math.Round(Math.Min(50000, radius / Math.Min(w, h) * 100000)) : null, shadow);
    public static ShapeElement Oval(double x, double y, double w, double h, ColorRef color, Stroke? stroke = null) => Shape("ellipse", x, y, w, h, Fill.Solid(color), stroke);
    /// <summary>İçinde yazı olan şekil.</summary>
    public static ShapeElement With(this ShapeElement s, string text, TextStyle st, HAlign a = HAlign.Center, VAlign v = VAlign.Middle, double inset = 6)
    {
        s.Text = TextBody.From(text, st, a, v); s.Text.InsetL = s.Text.InsetR = inset; s.Text.InsetT = s.Text.InsetB = Math.Min(inset, 4); return s;
    }
    public static ConnectorElement Line(double x1, double y1, double x2, double y2, ColorRef c, double w = 1.5, ArrowHead end = ArrowHead.None, DashKind dash = DashKind.Solid)
    {
        var l = new ConnectorElement { Stroke = new(c, w, dash), EndHead = end, Name = end == ArrowHead.None ? "Çizgi" : "Ok" }; l.SetPoints(new(x1, y1), new(x2, y2)); return l;
    }
    public static ConnectorElement Connect(SlideElement a, int sa, SlideElement b, int sb, ConnectorKind k, ColorRef c, double w = 1.75, ArrowHead end = ArrowHead.Triangle)
        => new() { Kind = k, StartId = a.Id, StartSite = sa, EndId = b.Id, EndSite = sb, Stroke = new(c, w), EndHead = end, Name = "Bağlantı", X = a.Center.X, Y = a.Center.Y, W = 1, H = 1 };
    public static IconElement Icon(string icon, double x, double y, double size, ColorRef c, double lw = 2) => new() { Icon = icon, X = x, Y = y, W = size, H = size, Color = c, LineWidth = lw, Name = "İkon" };
    public static ShapeElement Bullets(IEnumerable<string> items, double x, double y, double w, double h, TextStyle st, ColorRef? bullet = null, double after = 8, string ch = "•", double line = 1.05, TextRole role = TextRole.Body, BulletKind kind = BulletKind.Char)
    {
        var t = Text(string.Join("\n", items), x, y, w, h, st, role: role, line: line, after: after);
        foreach (var p in t.Text.Paragraphs) { p.Bullet = kind; p.BulletChar = ch; p.BulletColor = bullet; }
        return t;
    }
    public static ChartElement Chart(ChartKind k, double x, double y, double w, double h, string[] cats, params (string Name, double[] V)[] series)
        => new() { Kind = k, X = x, Y = y, W = w, H = h, Name = "Grafik", Categories = [.. cats], Series = series.Select(s => new ChartSeries { Name = s.Name, Values = s.V.Select(v => (double?)v).ToList() }).ToList(), Legend = series.Length > 1 || k is ChartKind.Pie or ChartKind.Doughnut ? LegendPos.Bottom : LegendPos.None };
}
