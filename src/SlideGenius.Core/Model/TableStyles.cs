namespace SlideGenius.Core.Model;

public sealed record CellLook(Fill Fill, ColorRef? TextColor, bool Bold, CellBorder Border);

/// <summary>Hazır tablo stilleri; ekran ve PPTX aynı sonucu kullanır.</summary>
public static class TableStyles
{
    public static readonly (string Id, string Name)[] All = [("modern", "Modern"), ("minimal", "Sade"), ("grid", "Izgara"), ("dark", "Koyu"), ("soft", "Yumuşak"), ("header", "Yalnız başlık"), ("office", "PowerPoint klasik"), ("columns", "Sütun vurgulu"), ("none", "Stilsiz")];

    public static CellLook Resolve(TableElement t, int r, int c, Theme th)
    {
        bool head = t.HeaderRow && r == 0, first = t.FirstColumn && c == 0, last = r + t.Cells[r][c].RowSpan >= t.Rows, band = t.Banded && (r - (t.HeaderRow ? 1 : 0)) % 2 == 1 && !head;
        var a = t.Accent; ColorRef onA = ColorMath.Contrast(a.Resolve(th) & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? "#FFFFFF" : "#12151C";
        ColorRef Tint(int n) => th.IsDark ? a with { Alpha = Math.Max(8, 100 - n) } : a with { Tint = n };
        Stroke S(ColorRef x, double w) => new(x, w);
        Fill f = Fill.None; ColorRef? tc = null; bool bold = head || first; var b = new CellBorder();
        switch (t.StyleId)
        {
            case "modern":
                if (head) { f = Fill.Solid(a); tc = onA; } else { if (band) f = Fill.Solid("text2@8"); b.B = S("text2@25", .75); }
                break;
            case "minimal":
                b.B = head ? S("text", 1.5) : last ? S("text", 1) : S("text2@30", .5); if (band) f = Fill.Solid("text2@5"); break;
            case "grid":
                var g = S("text2@55", .75); b = new() { L = g, T = g, R = g, B = g }; if (head) { f = Fill.Solid("bg2"); } else if (band) f = Fill.Solid("text2@5"); break;
            case "dark":
                f = Fill.Solid(head ? "#0E121B" : band ? "#252C3B" : "#1B202C"); tc = head ? a with { Tint = 30 } : "#E8ECF4"; b.B = S("#3A4356", .5); break;
            case "soft":
                f = Fill.Solid(head ? Tint(55) : band ? Tint(88) : Tint(78)); if (!th.IsDark) tc = "#1A1F2B"; b.B = b.T = b.L = b.R = S("bg", 2); break;
            case "office":
                f = Fill.Solid(head || first ? a : Tint(band || !t.Banded ? 90 : 80)); if (head || first) tc = onA; else if (!th.IsDark) tc = "#1A1F2B"; b.L = b.R = b.T = S("bg", 1); b.B = S("bg", head ? 3 : 1); break;
            case "header":
                if (head) { tc = a; b.B = S(a, 2.5); } else b.B = S("text2@22", .5); if (band) f = Fill.Solid("text2@5"); break;
            case "columns":
                if (c % 2 == 1) f = Fill.Solid(Tint(84)); if (head) { f = Fill.Solid(c % 2 == 1 ? a : a with { Tint = -20 }); tc = onA; } else { b.B = S("text2@22", .5); if (c % 2 == 1 && !th.IsDark) tc = "#1A1F2B"; } break;
        }
        var cell = t.Cells[r][c];
        if (first && !head && t.StyleId is "modern" or "minimal" or "header") tc = th.IsDark ? a with { Tint = 30 } : a;
        if (cell.Fill != null) f = cell.Fill;
        if (cell.Border != null) b = new() { L = cell.Border.L ?? b.L, T = cell.Border.T ?? b.T, R = cell.Border.R ?? b.R, B = cell.Border.B ?? b.B };
        return new(f, tc, bold, b);
    }
    /// <summary>Hücre metnine stil rengini ve kalınlığını uygular (kullanıcının seçtiği rengi ezmez).</summary>
    public static TextBody StyledText(TableCell cell, CellLook look)
    {
        if (look.TextColor == null && !look.Bold) return cell.Text;
        var b = cell.Text.Clone();
        b.ApplyStyle(s => s with { Color = look.TextColor != null && s.Color == (ColorRef)"text" ? look.TextColor.Value : s.Color, Bold = s.Bold || look.Bold });
        return b;
    }
}
