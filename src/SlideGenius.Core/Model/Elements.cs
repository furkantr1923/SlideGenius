using System.Text.Json.Serialization;

namespace SlideGenius.Core.Model;

/// <summary>Slayttaki her nesnenin ortak özellikleri. Birim: punto (1 inç = 72).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "tur")]
[JsonDerivedType(typeof(ShapeElement), "sekil")]
[JsonDerivedType(typeof(ConnectorElement), "baglanti")]
[JsonDerivedType(typeof(ImageElement), "gorsel")]
[JsonDerivedType(typeof(IconElement), "ikon")]
[JsonDerivedType(typeof(TableElement), "tablo")]
[JsonDerivedType(typeof(ChartElement), "grafik")]
[JsonDerivedType(typeof(MediaElement), "medya")]
[JsonDerivedType(typeof(FreeformElement), "cizim")]
[JsonDerivedType(typeof(GroupElement), "grup")]
public abstract class SlideElement
{
    public string Id { get; set; } = NewId();
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public double Rotation { get; set; }
    public bool FlipH { get; set; }
    public bool FlipV { get; set; }
    /// <summary>0-100</summary>
    public double Opacity { get; set; } = 100;
    public bool Locked { get; set; }
    public bool Hidden { get; set; }
    public Shadow? Shadow { get; set; }
    public string? AltText { get; set; }
    /// <summary>Morph geçişinde slaytlar arası eşleşme anahtarı; çoğaltmada korunur.</summary>
    public string? MorphKey { get; set; }

    [JsonIgnore] public Rect Bounds { get => new(X, Y, W, H); set { X = value.X; Y = value.Y; W = value.W; H = value.H; } }
    [JsonIgnore] public Pt Center => new(X + W / 2, Y + H / 2);
    [JsonIgnore] public abstract string KindName { get; }
    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    public virtual void Move(double dx, double dy) { X += dx; Y += dy; }
    /// <summary>Nesneyi yeni kutuya ölçekler.</summary>
    public virtual void SetBounds(Rect r) => Bounds = r;
    /// <summary>Dönüş dahil köşeler.</summary>
    public Pt[] Corners()
    {
        var c = Center;
        return [new Pt(X, Y).RotateAround(c, Rotation), new Pt(X + W, Y).RotateAround(c, Rotation), new Pt(X + W, Y + H).RotateAround(c, Rotation), new Pt(X, Y + H).RotateAround(c, Rotation)];
    }
    public Rect VisualBounds() => Rotation == 0 ? Bounds : Rect.FromPoints(Corners());
    public virtual void FreshIds() => Id = NewId();
    /// <summary>Kendisi ve varsa grup çocukları.</summary>
    public virtual IEnumerable<SlideElement> SelfAndDescendants() { yield return this; }
    public virtual IEnumerable<TextBody> TextBodies() => [];
    public virtual IEnumerable<string> MediaIds() => [];
    /// <summary>Boyut değişiminde yazı/kenarlık gibi iç ölçüleri de ölçekler (slayt boyutu değişimi, şablon).</summary>
    public virtual void ScaleContent(double k)
    {
        foreach (var t in TextBodies())
        {
            foreach (var p in t.Paragraphs)
            {
                foreach (var r in p.Runs) r.Style = r.Style with { Size = Math.Round(r.Style.Size * k, 1), Spacing = r.Style.Spacing * k };
                if (p.EndStyle != null) p.EndStyle = p.EndStyle with { Size = Math.Round(p.EndStyle.Size * k, 1) };
                p.SpaceBefore *= k; p.SpaceAfter *= k;
            }
            t.InsetL *= k; t.InsetT *= k; t.InsetR *= k; t.InsetB *= k;
        }
    }
}

/// <summary>Slayttaki görevi; tema ve PPTX yer tutucuları için.</summary>
public enum TextRole { None, Title, Subtitle, Body, SlideNumber, Footer }

/// <summary>PowerPoint hazır şekli; metin kutusu da bir şekildir.</summary>
public sealed class ShapeElement : SlideElement
{
    /// <summary>OOXML hazır şekil adı: rect, roundRect, ellipse...</summary>
    public string Geometry { get; set; } = "rect";
    public Dictionary<string, double>? Adjust { get; set; }
    /// <summary>Hazır şekil yerine özel yol (içe aktarılan custGeom). Koordinatlar PathW x PathH kutusunda.</summary>
    public string? CustomPath { get; set; }
    public double PathW { get; set; }
    public double PathH { get; set; }
    public Fill Fill { get; set; } = Fill.None;
    public Stroke? Stroke { get; set; }
    public TextBody Text { get; set; } = new();
    public bool IsTextBox { get; set; }
    public TextRole Role { get; set; }
    /// <summary>Yer tutucu ipucu; yalnız editörde görünür.</summary>
    public string? Prompt { get; set; }
    public override string KindName => IsTextBox ? "Metin" : "Şekil";
    public override IEnumerable<TextBody> TextBodies() { yield return Text; }
    public override IEnumerable<string> MediaIds() { if (Fill.MediaId != null) yield return Fill.MediaId; }
    public override void ScaleContent(double k) { base.ScaleContent(k); if (Stroke != null) Stroke.Width *= k; }
}

public enum ConnectorKind { Straight, Elbow, Curved }
public enum ArrowHead { None, Triangle, Arrow, Oval, Diamond, Stealth }
/// <summary>Çizgi/ok; uçları nesnelerin bağlantı noktalarına yapışabilir.</summary>
public sealed class ConnectorElement : SlideElement
{
    public ConnectorKind Kind { get; set; }
    public Stroke Stroke { get; set; } = new("text", 2);
    public ArrowHead StartHead { get; set; }
    public ArrowHead EndHead { get; set; }
    public string? StartId { get; set; }
    public int StartSite { get; set; }
    public string? EndId { get; set; }
    public int EndSite { get; set; }
    /// <summary>Dirsek/eğri dikey başlasın mı (organizasyon şeması gibi).</summary>
    public bool Vertical { get; set; }
    /// <summary>Dirsek kırılma oranı (0-1).</summary>
    public double Bend { get; set; } = .5;

    [JsonIgnore] public Pt Start => new(FlipH ? X + W : X, FlipV ? Y + H : Y);
    [JsonIgnore] public Pt End => new(FlipH ? X : X + W, FlipV ? Y : Y + H);
    public void SetPoints(Pt a, Pt b)
    {
        X = Math.Min(a.X, b.X); Y = Math.Min(a.Y, b.Y); W = Math.Abs(a.X - b.X); H = Math.Abs(a.Y - b.Y);
        FlipH = b.X < a.X; FlipV = b.Y < a.Y; Rotation = 0;
    }
    /// <summary>Dirsekli/eğri hattın ara noktaları.</summary>
    public Pt[] Route()
    {
        Pt a = Start, b = End;
        if (Kind == ConnectorKind.Straight) return [a, b];
        if (Vertical) { double m = a.Y + (b.Y - a.Y) * Bend; return [a, new(a.X, m), new(b.X, m), b]; }
        double x = a.X + (b.X - a.X) * Bend; return [a, new(x, a.Y), new(x, b.Y), b];
    }
    public override string KindName => StartHead != ArrowHead.None || EndHead != ArrowHead.None ? "Ok" : "Çizgi";
    public override void ScaleContent(double k) => Stroke.Width *= k;
}

public sealed class ImageElement : SlideElement
{
    public string MediaId { get; set; } = "";
    // Kırpma oranları (0-1)
    public double CropL { get; set; }
    public double CropT { get; set; }
    public double CropR { get; set; }
    public double CropB { get; set; }
    /// <summary>Maske şekli (OOXML hazır şekil adı).</summary>
    public string Mask { get; set; } = "rect";
    public Dictionary<string, double>? MaskAdjust { get; set; }
    public Stroke? Stroke { get; set; }
    public bool Grayscale { get; set; }
    public double Brightness { get; set; }
    public override string KindName => "Görsel";
    public override IEnumerable<string> MediaIds() { if (MediaId.Length > 0) yield return MediaId; }

    /// <summary>Görseli kutuyu kaplayacak şekilde ortadan kırpar.</summary>
    public void CropToFill(double pxW, double pxH)
    {
        CropL = CropT = CropR = CropB = 0;
        if (pxW <= 0 || pxH <= 0 || W <= 0 || H <= 0) return;
        double img = pxW / pxH, box = W / H;
        if (img > box) CropL = CropR = (1 - box / img) / 2; else CropT = CropB = (1 - img / box) / 2;
    }
}

/// <summary>Vektör ikon; rengi ve kalınlığı değişir, PPTX'e düzenlenebilir şekil olarak gider.</summary>
public sealed class IconElement : SlideElement
{
    public string Icon { get; set; } = "star";
    public ColorRef Color { get; set; } = "accent1";
    /// <summary>24 birimlik ızgarada çizgi kalınlığı.</summary>
    public double LineWidth { get; set; } = 2;
    public override string KindName => "İkon";
}

public sealed class CellBorder { public Stroke? L { get; set; } public Stroke? T { get; set; } public Stroke? R { get; set; } public Stroke? B { get; set; } }
public sealed class TableCell
{
    public TextBody Text { get; set; } = new() { Anchor = VAlign.Middle };
    /// <summary>Boşsa tablo stilinden gelir.</summary>
    public Fill? Fill { get; set; }
    public CellBorder? Border { get; set; }
    public int RowSpan { get; set; } = 1;
    public int ColSpan { get; set; } = 1;
    /// <summary>Başka hücrenin birleşimi içinde kaldıysa true.</summary>
    public bool Merged { get; set; }
}
public sealed class TableElement : SlideElement
{
    public List<double> ColWidths { get; set; } = [];
    public List<double> RowHeights { get; set; } = [];
    public List<List<TableCell>> Cells { get; set; } = [];
    public string StyleId { get; set; } = "modern";
    public ColorRef Accent { get; set; } = "accent1";
    public bool HeaderRow { get; set; } = true;
    public bool Banded { get; set; } = true;
    public bool FirstColumn { get; set; }
    [JsonIgnore] public int Rows => RowHeights.Count;
    [JsonIgnore] public int Cols => ColWidths.Count;
    public override string KindName => "Tablo";
    public override IEnumerable<TextBody> TextBodies() => Cells.SelectMany(r => r).Where(c => !c.Merged).Select(c => c.Text);
    public override void SetBounds(Rect r)
    {
        double kx = W > 0 ? r.W / W : 1, ky = H > 0 ? r.H / H : 1;
        for (int i = 0; i < ColWidths.Count; i++) ColWidths[i] *= kx;
        for (int i = 0; i < RowHeights.Count; i++) RowHeights[i] *= ky;
        Bounds = r;
    }
    public void SyncSize() { W = ColWidths.Sum(); H = RowHeights.Sum(); }
    public Rect CellRect(int r, int c)
    {
        var cell = Cells[r][c];
        return new(X + ColWidths.Take(c).Sum(), Y + RowHeights.Take(r).Sum(), ColWidths.Skip(c).Take(cell.ColSpan).Sum(), RowHeights.Skip(r).Take(cell.RowSpan).Sum());
    }
}

public enum ChartKind { Column, Bar, Line, Pie, Doughnut, Area, Scatter }
public enum LegendPos { None, Bottom, Right, Top }
public sealed class ChartSeries
{
    public string Name { get; set; } = "";
    public List<double?> Values { get; set; } = [];
    /// <summary>Dağılım grafiğinde X değerleri.</summary>
    public List<double>? XValues { get; set; }
    public ColorRef? Color { get; set; }
}
public sealed class ChartElement : SlideElement
{
    public ChartKind Kind { get; set; }
    public List<string> Categories { get; set; } = [];
    public List<ChartSeries> Series { get; set; } = [];
    public string? Title { get; set; }
    public string? XTitle { get; set; }
    public string? YTitle { get; set; }
    public LegendPos Legend { get; set; } = LegendPos.Bottom;
    public bool ShowLabels { get; set; }
    public bool ShowGrid { get; set; } = true;
    public bool ShowAxes { get; set; } = true;
    public bool Stacked { get; set; }
    /// <summary>Yığılmış grafikte her kategoriyi %100'e tamamlar.</summary>
    public bool Percent { get; set; }
    public bool Smooth { get; set; }
    public double? YMin { get; set; }
    public double? YMax { get; set; }
    /// <summary>Sayı biçimi: #,##0 · 0.0 · 0% gibi.</summary>
    public string NumberFormat { get; set; } = "General";
    public double FontSize { get; set; } = 12;
    public ColorRef TextColor { get; set; } = "text2";
    /// <summary>Tek seride her noktayı ayrı renge boyar (pasta/halkada her zaman).</summary>
    public bool VaryColors { get; set; }
    public List<ColorRef>? PointColors { get; set; }
    /// <summary>Sütunlar arası boşluk (%).</summary>
    public int GapWidth { get; set; } = 70;
    public override string KindName => "Grafik";
    public override void ScaleContent(double k) => FontSize = Math.Round(FontSize * k, 1);
    public ColorRef SeriesColor(int i, Theme t) => i < Series.Count && Series[i].Color is { } c ? c : t.ChartColor(i);
    public ColorRef PointColor(int i, Theme t) => PointColors != null && i < PointColors.Count ? PointColors[i] : t.ChartColor(i);
}

public enum MediaStart { OnClick, Auto }
public sealed class MediaElement : SlideElement
{
    public string MediaId { get; set; } = "";
    public bool IsVideo { get; set; }
    public string? PosterId { get; set; }
    public MediaStart Start { get; set; }
    /// <summary>0-100</summary>
    public int Volume { get; set; } = 80;
    public bool Loop { get; set; }
    public bool Muted { get; set; }
    public override string KindName => IsVideo ? "Video" : "Ses";
    public override IEnumerable<string> MediaIds() { if (MediaId.Length > 0) yield return MediaId; if (PosterId != null) yield return PosterId; }
}

/// <summary>Serbest çizim ve çokgen. Noktalar 0-1 aralığında kutuya görelidir.</summary>
public sealed class FreeformElement : SlideElement
{
    public List<Pt> Points { get; set; } = [];
    public bool Closed { get; set; }
    public bool Smooth { get; set; } = true;
    public Fill Fill { get; set; } = Fill.None;
    public Stroke? Stroke { get; set; } = new("accent1", 3);
    public override string KindName => Closed ? "Çokgen" : "Serbest çizim";
    public static FreeformElement FromPoints(IList<Pt> abs, bool closed)
    {
        var b = Rect.FromPoints(abs); double w = Math.Max(b.W, .01), h = Math.Max(b.H, .01);
        return new() { X = b.X, Y = b.Y, W = w, H = h, Closed = closed, Smooth = !closed, Points = abs.Select(p => new Pt(Math.Round((p.X - b.X) / w, 5), Math.Round((p.Y - b.Y) / h, 5))).ToList() };
    }
    public override void ScaleContent(double k) { if (Stroke != null) Stroke.Width *= k; }
}

/// <summary>Grup; çocuklar slayt koordinatındadır, grubun dönüşü hepsine birden uygulanır.</summary>
public sealed class GroupElement : SlideElement
{
    public List<SlideElement> Children { get; set; } = [];
    /// <summary>Diyagram aracından geldiyse türü.</summary>
    public string? Diagram { get; set; }
    /// <summary>Diyagramın yeniden düzenlenebilir maddeleri.</summary>
    public List<DiagramItem>? Items { get; set; }
    public override string KindName => Diagram != null ? "Diyagram" : "Grup";
    public override void Move(double dx, double dy) { base.Move(dx, dy); foreach (var c in Children) c.Move(dx, dy); }
    public override void SetBounds(Rect r)
    {
        double kx = W > 0 ? r.W / W : 1, ky = H > 0 ? r.H / H : 1;
        foreach (var c in Children) c.SetBounds(new(r.X + (c.X - X) * kx, r.Y + (c.Y - Y) * ky, c.W * kx, c.H * ky));
        Bounds = r;
    }
    public void FitToChildren()
    {
        if (Children.Count == 0) return;
        Bounds = Children.Select(c => c.VisualBounds()).Aggregate((a, b) => a.Union(b));
    }
    public override void FreshIds()
    {
        var map = new Dictionary<string, string>();
        foreach (var c in Children) { var o = c.Id; c.FreshIds(); map[o] = c.Id; }
        foreach (var c in Children.OfType<ConnectorElement>())
        {
            if (c.StartId != null && map.TryGetValue(c.StartId, out var s)) c.StartId = s;
            if (c.EndId != null && map.TryGetValue(c.EndId, out var e)) c.EndId = e;
        }
        base.FreshIds();
    }
    public override IEnumerable<SlideElement> SelfAndDescendants() { yield return this; foreach (var c in Children) foreach (var d in c.SelfAndDescendants()) yield return d; }
    public override IEnumerable<TextBody> TextBodies() => Children.SelectMany(c => c.TextBodies());
    public override IEnumerable<string> MediaIds() => Children.SelectMany(c => c.MediaIds());
    public override void ScaleContent(double k) { foreach (var c in Children) c.ScaleContent(k); }
}

public sealed class DiagramItem
{
    public string Text { get; set; } = "";
    public string Detail { get; set; } = "";
    /// <summary>Hiyerarşi düzeyi (0 kök).</summary>
    public int Level { get; set; }
    public double Value { get; set; }
    public DiagramItem() { }
    public DiagramItem(string t, string d = "", int level = 0, double value = 0) { Text = t; Detail = d; Level = level; Value = value; }
}
