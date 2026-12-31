using System.Text;
using System.Text.Json.Serialization;

namespace SlideGenius.Core.Model;

public enum HAlign { Left, Center, Right, Justify }
public enum VAlign { Top, Middle, Bottom }
public enum AutoFitMode { None, Shrink, GrowBox }
public enum BulletKind { None, Char, Number, Letter }

/// <summary>Karakter biçimi. Font "+h" başlık, "+b" gövde yazı tipine bağlıdır.</summary>
public sealed record TextStyle
{
    public string Font { get; init; } = "+b";
    public double Size { get; init; } = 18;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public bool Underline { get; init; }
    public bool Strike { get; init; }
    public ColorRef Color { get; init; } = "text";
    public ColorRef? Highlight { get; init; }
    /// <summary>Harf aralığı (pt).</summary>
    public double Spacing { get; init; }
    /// <summary>Üst simge +, alt simge − (yüzde).</summary>
    public int Baseline { get; init; }
    public string? Link { get; init; }
}

public sealed class Run
{
    public string Text { get; set; } = "";
    public TextStyle Style { get; set; } = new();
    public Run() { }
    public Run(string t, TextStyle s) { Text = t; Style = s; }
}

public sealed class Paragraph
{
    public List<Run> Runs { get; set; } = [];
    public HAlign Align { get; set; }
    public double LineSpacing { get; set; } = 1;
    public double SpaceBefore { get; set; }
    public double SpaceAfter { get; set; }
    public int Level { get; set; }
    public BulletKind Bullet { get; set; }
    public string BulletChar { get; set; } = "•";
    public ColorRef? BulletColor { get; set; }
    public int StartAt { get; set; } = 1;
    /// <summary>Boş paragrafın yazı biçimi.</summary>
    public TextStyle? EndStyle { get; set; }

    [JsonIgnore] public string Text => string.Concat(Runs.Select(r => r.Text));
    [JsonIgnore] public int Length => Runs.Sum(r => r.Text.Length);
    [JsonIgnore] public TextStyle FirstStyle => Runs.Count > 0 ? Runs[0].Style : EndStyle ?? new();
    /// <summary>Madde girintisi (pt).</summary>
    [JsonIgnore] public double Indent => Bullet != BulletKind.None ? Math.Max(14, FirstStyle.Size * 1.05) : 0;
    [JsonIgnore] public double LeftMargin => Level * Math.Max(16, FirstStyle.Size * 1.1) + Indent;

    public Paragraph CloneEmpty() => new() { Align = Align, LineSpacing = LineSpacing, SpaceBefore = SpaceBefore, SpaceAfter = SpaceAfter, Level = Level, Bullet = Bullet, BulletChar = BulletChar, BulletColor = BulletColor, StartAt = StartAt, EndStyle = EndStyle };
    public Paragraph Clone() { var p = CloneEmpty(); p.Runs = Runs.Select(r => new Run(r.Text, r.Style)).ToList(); return p; }

    /// <summary>Aynı biçimli komşu parçaları birleştirir, boşları atar.</summary>
    public void Normalize()
    {
        if (Runs.Count > 0 && Runs.All(r => r.Text.Length == 0)) EndStyle = Runs[0].Style;
        Runs.RemoveAll(r => r.Text.Length == 0);
        for (int i = Runs.Count - 1; i > 0; i--)
            if (Runs[i].Style == Runs[i - 1].Style) { Runs[i - 1].Text += Runs[i].Text; Runs.RemoveAt(i); }
    }
    public TextStyle StyleAt(int offset)
    {
        int p = 0;
        foreach (var r in Runs) { p += r.Text.Length; if (offset <= p && r.Text.Length > 0) return r.Style; }
        return Runs.Count > 0 ? Runs[^1].Style : EndStyle ?? new();
    }
}

public readonly record struct TextPos(int Para, int Offset) : IComparable<TextPos>
{
    public int CompareTo(TextPos o) => Para != o.Para ? Para.CompareTo(o.Para) : Offset.CompareTo(o.Offset);
    public static bool operator <(TextPos a, TextPos b) => a.CompareTo(b) < 0;
    public static bool operator >(TextPos a, TextPos b) => a.CompareTo(b) > 0;
    public static bool operator <=(TextPos a, TextPos b) => a.CompareTo(b) <= 0;
    public static bool operator >=(TextPos a, TextPos b) => a.CompareTo(b) >= 0;
}

public sealed class TextBody
{
    public List<Paragraph> Paragraphs { get; set; } = [new()];
    public VAlign Anchor { get; set; }
    public double InsetL { get; set; } = 7.2;
    public double InsetT { get; set; } = 3.6;
    public double InsetR { get; set; } = 7.2;
    public double InsetB { get; set; } = 3.6;
    public AutoFitMode AutoFit { get; set; }
    public bool Wrap { get; set; } = true;
    /// <summary>Kutu içindeki yazının dönüşü: 0, 90 veya 270.</summary>
    public int VertRotation { get; set; }

    [JsonIgnore] public string PlainText => string.Join("\n", Paragraphs.Select(p => p.Text.Replace('\v', '\n')));
    [JsonIgnore] public bool IsEmpty => Paragraphs.All(p => p.Length == 0);

    public static TextBody From(string text, TextStyle style, HAlign align = HAlign.Left, VAlign anchor = VAlign.Top)
    {
        var b = new TextBody { Anchor = anchor, Paragraphs = [] };
        foreach (var l in text.Replace("\r", "").Split('\n'))
        {
            var p = new Paragraph { Align = align, EndStyle = style };
            if (l.Length > 0) p.Runs.Add(new(l, style));
            b.Paragraphs.Add(p);
        }
        return b;
    }

    public TextPos End => new(Paragraphs.Count - 1, Paragraphs[^1].Length);

    /// <summary>Metni değiştirir, paragraf ve ilk karakter biçimini korur.</summary>
    public void SetPlainText(string text)
    {
        var tpl = Paragraphs.Count > 0 ? Paragraphs : [new()];
        var list = new List<Paragraph>(); int i = 0;
        foreach (var l in text.Replace("\r", "").Split('\n'))
        {
            var src = tpl[Math.Min(i++, tpl.Count - 1)]; var p = src.CloneEmpty(); p.EndStyle = src.FirstStyle;
            if (l.Length > 0) p.Runs.Add(new(l, src.FirstStyle));
            list.Add(p);
        }
        Paragraphs = list;
    }

    public TextPos Insert(TextPos at, string text, TextStyle? style = null)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");
        var parts = text.Split('\n');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) at = SplitParagraph(at);
            if (parts[i].Length == 0) continue;
            var p = Paragraphs[at.Para]; var st = style ?? p.StyleAt(at.Offset);
            int o = 0, k = 0;
            while (k < p.Runs.Count && o + p.Runs[k].Text.Length < at.Offset) o += p.Runs[k++].Text.Length;
            if (k == p.Runs.Count) p.Runs.Add(new(parts[i], st));
            else
            {
                var r = p.Runs[k]; int c = at.Offset - o;
                if (r.Style == st) r.Text = r.Text.Insert(c, parts[i]);
                else { p.Runs.Insert(k + 1, new(parts[i], st)); p.Runs.Insert(k + 2, new(r.Text[c..], r.Style)); r.Text = r.Text[..c]; }
            }
            p.Normalize();
            at = at with { Offset = at.Offset + parts[i].Length };
        }
        return at;
    }

    public TextPos SplitParagraph(TextPos at)
    {
        var p = Paragraphs[at.Para]; var st = p.StyleAt(at.Offset); var q = p.CloneEmpty(); q.EndStyle = st;
        SplitRunAt(p, at.Offset, out int idx);
        q.Runs = p.Runs.Skip(idx).ToList(); p.Runs.RemoveRange(idx, p.Runs.Count - idx);
        p.EndStyle = st; p.Normalize(); q.Normalize();
        Paragraphs.Insert(at.Para + 1, q);
        return new(at.Para + 1, 0);
    }

    static void SplitRunAt(Paragraph p, int offset, out int index)
    {
        int o = 0;
        for (index = 0; index < p.Runs.Count; index++)
        {
            int len = p.Runs[index].Text.Length;
            if (offset <= o) return;
            if (offset < o + len)
            {
                var r = p.Runs[index]; p.Runs.Insert(index + 1, new(r.Text[(offset - o)..], r.Style)); r.Text = r.Text[..(offset - o)]; index++; return;
            }
            o += len;
        }
    }

    public TextPos Delete(TextPos a, TextPos b)
    {
        if (b < a) (a, b) = (b, a);
        if (a == b) return a;
        var p = Paragraphs[a.Para]; var st = p.StyleAt(a.Offset + 1);
        if (a.Para == b.Para) { SplitRunAt(p, a.Offset, out int i); SplitRunAt(p, b.Offset, out int j); p.Runs.RemoveRange(i, j - i); }
        else
        {
            var q = Paragraphs[b.Para];
            SplitRunAt(p, a.Offset, out int i); p.Runs.RemoveRange(i, p.Runs.Count - i);
            SplitRunAt(q, b.Offset, out int j); p.Runs.AddRange(q.Runs.Skip(j));
            Paragraphs.RemoveRange(a.Para + 1, b.Para - a.Para);
        }
        if (p.Runs.Count == 0) p.EndStyle = st;
        p.Normalize();
        return a;
    }

    public string GetText(TextPos a, TextPos b)
    {
        if (b < a) (a, b) = (b, a);
        var sb = new StringBuilder();
        for (int i = a.Para; i <= b.Para; i++)
        {
            var t = Paragraphs[i].Text; int s = i == a.Para ? a.Offset : 0, e = i == b.Para ? b.Offset : t.Length;
            sb.Append(t, s, e - s); if (i < b.Para) sb.Append('\n');
        }
        return sb.ToString().Replace('\v', '\n');
    }

    /// <summary>Seçili aralığa karakter biçimi uygular.</summary>
    public void ApplyStyle(TextPos a, TextPos b, Func<TextStyle, TextStyle> f)
    {
        if (b < a) (a, b) = (b, a);
        for (int i = a.Para; i <= b.Para; i++)
        {
            var p = Paragraphs[i]; int s = i == a.Para ? a.Offset : 0, e = i == b.Para ? b.Offset : p.Length;
            SplitRunAt(p, s, out int si); SplitRunAt(p, e, out int ei);
            for (int k = si; k < ei; k++) p.Runs[k].Style = f(p.Runs[k].Style);
            if (p.Length == 0 || (s == 0 && e == p.Length)) p.EndStyle = f(p.EndStyle ?? p.FirstStyle);
            p.Normalize();
        }
    }
    public void ApplyStyle(Func<TextStyle, TextStyle> f) => ApplyStyle(new(0, 0), End, f);
    public TextBody Clone() => new() { Paragraphs = Paragraphs.Select(p => p.Clone()).ToList(), Anchor = Anchor, InsetL = InsetL, InsetT = InsetT, InsetR = InsetR, InsetB = InsetB, AutoFit = AutoFit, Wrap = Wrap, VertRotation = VertRotation };
}
