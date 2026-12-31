using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;
using SlideGenius.Core.Model;

namespace SlideGenius.Infrastructure;

/// <summary>CSV ve XLSX dosyasından tablo/grafik verisi okur.</summary>
public static class DataImport
{
    const int MaxRows = 2000, MaxCols = 100;
    public static List<List<string>> Read(string path, int sheet = 0) => Path.GetExtension(path).ToLowerInvariant() switch { ".xlsx" or ".xlsm" => Xlsx(path, sheet), ".csv" or ".tsv" or ".txt" => ParseCsv(Text(path)), _ => throw new NotSupportedException("Yalnız CSV ve XLSX dosyaları okunur.") };
    static string Text(string p) { var b = File.ReadAllBytes(p); try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch (DecoderFallbackException) { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(1254).GetString(b); } }
    public static List<List<string>> ParseCsv(string t)
    {
        var first = t.Split('\n')[0]; char d = new[] { ';', '\t', ',', '|' }.OrderByDescending(c => first.Count(x => x == c)).First(); var rows = new List<List<string>>(); var row = new List<string>(); var sb = new StringBuilder(); bool q = false;
        for (int i = 0; i < t.Length; i++) { char c = t[i]; if (q) { if (c == '"') { if (i + 1 < t.Length && t[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(c); } else if (c == '"' && sb.Length == 0) q = true; else if (c == d) { row.Add(sb.ToString().Trim()); sb.Clear(); } else if (c == '\n') { row.Add(sb.ToString().Trim()); sb.Clear(); rows.Add(row); row = []; if (rows.Count >= MaxRows) break; } else if (c != '\r') sb.Append(c); }
        if (sb.Length > 0 || row.Count > 0) { row.Add(sb.ToString().Trim()); rows.Add(row); } return Clean(rows);
    }
    public static List<string> SheetNames(string path) { using var d = SpreadsheetDocument.Open(path, false); return d.WorkbookPart!.Workbook!.Descendants<S.Sheet>().Select(s => s.Name?.Value ?? "").ToList(); }
    static List<List<string>> Xlsx(string path, int sheet)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var d = SpreadsheetDocument.Open(fs, false); var wb = d.WorkbookPart!; var sh = wb.Workbook!.Descendants<S.Sheet>().ElementAt(sheet); var ws = (WorksheetPart)wb.GetPartById(sh.Id!); var ss = wb.SharedStringTablePart?.SharedStringTable?.Elements<S.SharedStringItem>().Select(i => i.InnerText).ToArray() ?? []; var xf = wb.WorkbookStylesPart?.Stylesheet?.CellFormats?.Elements<S.CellFormat>().ToArray() ?? []; var rows = new List<List<string>>();
            foreach (var r in ws.Worksheet!.Descendants<S.Row>().Take(MaxRows))
            {
                int ri = (int)(r.RowIndex?.Value ?? (uint)rows.Count + 1); while (rows.Count < ri - 1 && rows.Count < MaxRows) rows.Add([]); var l = new List<string>();
                foreach (var c in r.Elements<S.Cell>()) { int ci = Col(c.CellReference?.Value) is var k && k >= 0 ? k : l.Count; if (ci >= MaxCols) break; while (l.Count < ci) l.Add(""); l.Add(Val(c)); } rows.Add(l);
            }
            return Clean(rows);
            string Val(S.Cell c) { var v = c.CellValue?.InnerText ?? c.InnerText; if (c.DataType?.Value == S.CellValues.SharedString) return int.TryParse(v, out var i) && i < ss.Length ? ss[i] : v; if (c.DataType != null && c.DataType.Value != S.CellValues.Number) return c.DataType.Value == S.CellValues.Boolean ? v == "1" ? "DOĞRU" : "YANLIŞ" : c.InlineString?.InnerText ?? v; if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return v; uint f = c.StyleIndex != null && c.StyleIndex.Value < xf.Length ? xf[c.StyleIndex.Value].NumberFormatId?.Value ?? 0 : 0; if (f is >= 14 and <= 17 or 22) return DateTime.FromOADate(n).ToString("dd.MM.yyyy"); return n.ToString("0.############", new CultureInfo("tr-TR")); }
            static int Col(string? r) { if (r == null) return -1; int n = 0; foreach (var ch in r) if (char.IsAsciiLetter(ch)) n = n * 26 + char.ToUpperInvariant(ch) - 'A' + 1; else break; return n - 1; }
        }
        catch (Exception e) when (e is not NotSupportedException) { throw new InvalidDataException("Excel dosyası okunamadı. Dosya bozuk veya parola korumalı olabilir.", e); }
    }
    static List<List<string>> Clean(List<List<string>> r) { while (r.Count > 0 && r[^1].All(string.IsNullOrWhiteSpace)) r.RemoveAt(r.Count - 1); r.RemoveAll(x => x.All(string.IsNullOrWhiteSpace)); if (r.Count == 0) return [[""]]; int w = Math.Max(1, r.Max(x => x.FindLastIndex(v => v.Length > 0) + 1)); foreach (var x in r) { while (x.Count < w) x.Add(""); if (x.Count > w) x.RemoveRange(w, x.Count - w); } return r; }
    /// <summary>1.234,5 · 1234.5 · %12 · ₺1.200 biçimlerini çözer.</summary>
    public static double? Number(string s)
    {
        s = new string(s.Where(c => char.IsDigit(c) || c is '.' or ',' or '-').ToArray()); if (s.Length == 0 || !s.Any(char.IsDigit)) return null; int d = s.LastIndexOf('.'), c2 = s.LastIndexOf(','); if (d >= 0 && c2 >= 0) s = d > c2 ? s.Replace(",", "") : s.Replace(".", "").Replace(',', '.'); else if (c2 >= 0) s = s.Count(x => x == ',') > 1 ? s.Replace(",", "") : s.Replace(',', '.'); else if (d >= 0 && (s.Count(x => x == '.') > 1 || s.Length - d == 4 && d <= 4 && s.TrimStart('-')[0] != '0')) s = s.Replace(".", ""); return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
    /// <summary>İlk satır seri adları, ilk sütun kategoriler. Dağılımda ilk sütun X'tir.</summary>
    public static void FillChart(ChartElement c, List<List<string>> rows)
    {
        bool head = rows.Count > 1 && rows[0].Skip(1).All(v => Number(v) == null || !char.IsDigit(v.Trim()[0]) || rows[0][0].Length == 0); var body = head ? rows.Skip(1).ToList() : rows; int n = rows.Max(r => r.Count); bool cat = n > 1; var old = c.Series.ToList(); c.Categories = body.Select((r, i) => cat ? r[0] : (i + 1).ToString()).ToList(); c.Series = [];
        for (int k = cat ? 1 : 0; k < n; k++) { var s = new ChartSeries { Name = head && rows[0][k].Length > 0 ? rows[0][k] : $"Seri {k + (cat ? 0 : 1)}", Values = body.Select(r => Number(r[k])).ToList(), Color = old.ElementAtOrDefault(c.Series.Count)?.Color }; if (s.Values.All(v => v == null)) continue; if (c.Kind == ChartKind.Scatter) s.XValues = body.Select((r, i) => Number(r[0]) ?? i + 1).ToList(); c.Series.Add(s); }
        if (c.Series.Count == 0) throw new InvalidDataException("Dosyada sayı içeren sütun bulunamadı.");
    }
}

/// <summary>Belgelerden düz metin çıkarır; "# " ile başlayan satırlar başlıktır.</summary>
public static class DocumentText
{
    public static readonly string[] Ext = [".txt", ".md", ".docx", ".pdf"];
    public static string Read(string path, int maxChars = 200_000)
    {
        string t = Path.GetExtension(path).ToLowerInvariant() switch { ".docx" => Docx(path), ".pdf" => Pdf(path), ".txt" or ".md" => File.ReadAllText(path), _ => throw new NotSupportedException("TXT, MD, DOCX ve PDF dosyaları okunur.") }; if (string.IsNullOrWhiteSpace(t)) throw new InvalidDataException("Belgede okunabilir metin bulunamadı. Taranmış bir PDF ise önce metne dönüştürülmesi gerekir."); return t.Length > maxChars ? t[..maxChars] : t;
    }
    static string Docx(string p)
    {
        try { using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var d = WordprocessingDocument.Open(fs, false); var sb = new StringBuilder(); foreach (var e in d.MainDocumentPart!.Document!.Body!.Descendants<W.Paragraph>()) { var t = string.Concat(e.Descendants<W.Text>().Select(x => x.Text)); if (t.Trim().Length == 0) { sb.AppendLine(); continue; } var st = e.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? ""; if (st.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) || st.StartsWith("Balk") || st is "Title" or "KonuBal") sb.Append("# "); else if (e.ParagraphProperties?.NumberingProperties != null) sb.Append("- "); sb.AppendLine(t); } return sb.ToString(); }
        catch (Exception e) when (e is not NotSupportedException) { throw new InvalidDataException("Word belgesi okunamadı.", e); }
    }
    static string Pdf(string p)
    {
        try
        {
            using var d = UglyToad.PdfPig.PdfDocument.Open(p); var sb = new StringBuilder(); foreach (var pg in d.GetPages().Take(200)) { var lines = pg.GetWords().GroupBy(w => Math.Round(w.BoundingBox.Bottom / 3)).OrderByDescending(g => g.Key).Select(g => (T: string.Join(' ', g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)), S: g.Average(w => w.Letters.Average(l => l.PointSize)), Y: g.Average(w => w.BoundingBox.Bottom))).ToList(); if (lines.Count == 0) continue; double med = lines.Select(l => l.S).Order().ElementAt(lines.Count / 2), prev = double.NaN; foreach (var l in lines) { if (!double.IsNaN(prev) && prev - l.Y > med * 1.9) sb.AppendLine(); if (l.S > med * 1.25 && l.T.Length < 120) sb.Append("\n# "); sb.AppendLine(l.T); prev = l.Y; } sb.AppendLine(); } return sb.ToString();
        }
        catch (Exception e) { throw new InvalidDataException("PDF okunamadı. Dosya bozuk veya parola korumalı olabilir.", e); }
    }
}

/// <summary>Hunspell sözlükleriyle çevrimdışı yazım denetimi.</summary>
public sealed class SpellService(string dictDir)
{
    readonly Dictionary<string, Lazy<WeCantSpell.Hunspell.WordList?>> _d = new() { ["tr"] = new(() => Load(dictDir, "tr_TR")), ["en"] = new(() => Load(dictDir, "en_US")) }; readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string), bool> _c = new(); public HashSet<string> Custom { get; } = new(StringComparer.CurrentCultureIgnoreCase);
    static WeCantSpell.Hunspell.WordList? Load(string dir, string n) { var a = Path.Combine(dir, n + ".aff.gz"); if (!File.Exists(a)) return null; static MemoryStream Un(string f) { var m = new MemoryStream(); using var g = new GZipStream(File.OpenRead(f), CompressionMode.Decompress); g.CopyTo(m); m.Position = 0; return m; } using var x = Un(Path.Combine(dir, n + ".dic.gz")); using var y = Un(a); return WeCantSpell.Hunspell.WordList.CreateFromStreams(x, y); }
    public void Warm(string lang) => _ = _d[lang].Value;
    public bool Check(string w, string lang) { if (w.Length < 2 || w.Any(char.IsDigit) || Custom.Contains(w) || (w.Length <= 5 && w.All(char.IsUpper))) return true; return _c.GetOrAdd((w, lang), _ => { var l = _d[lang].Value; if (l == null || l.Check(w)) return true; int ap = w.IndexOfAny(['\'', '’']); if (ap > 0) return ap < 2 || char.IsUpper(w[0]) || l.Check(w[..ap]); var c = new CultureInfo(lang == "tr" ? "tr-TR" : "en-US"); return l.Check(w.ToLower(c)); }); }
    public List<string> Suggest(string w, string lang) => _d[lang].Value?.Suggest(w).Take(6).ToList() ?? [];
    public static IEnumerable<(int Start, string Word)> Words(string t) { int i = 0; while (i < t.Length) { if (!char.IsLetter(t[i])) { i++; continue; } int s = i; while (i < t.Length && (char.IsLetterOrDigit(t[i]) || (t[i] is '\'' or '’' && i + 1 < t.Length && char.IsLetter(t[i + 1])))) i++; bool skip = (s > 0 && t[s - 1] is '@' or '.' or '/' or '#') || (i < t.Length && t[i] is '@' or '/') || (i + 1 < t.Length && t[i] == '.' && char.IsLetter(t[i + 1])); if (!skip) yield return (s, t[s..i]); } }
    public List<(int Start, string Word)> Errors(string text, string lang) => Words(text).Where(w => !Check(w.Word, lang)).ToList();
}
