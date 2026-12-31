using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using S = DocumentFormat.OpenXml.Spreadsheet;
using SlideGenius.Core.Model;
using static SlideGenius.Pptx.Dml;

namespace SlideGenius.Pptx;

/// <summary>Grafiği PowerPoint'te "Verileri Düzenle" ile açılan gerçek grafik olarak yazar.</summary>
static class ChartWriter
{
    static string Col(int i) { var s = ""; for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s; return s; }
    public static byte[] Workbook(ChartElement c)
    {
        using var ms = new MemoryStream();
        using (var d = SpreadsheetDocument.Create(ms, SpreadsheetDocumentType.Workbook))
        {
            var wb = d.AddWorkbookPart(); wb.Workbook = new S.Workbook(); var ws = wb.AddNewPart<WorksheetPart>(); var data = new S.SheetData(); ws.Worksheet = new S.Worksheet(data);
            wb.Workbook.AppendChild(new S.Sheets(new S.Sheet { Id = wb.GetIdOfPart(ws), SheetId = 1, Name = "Sheet1" }));
            S.Cell T(int col, int row, string v) => new() { CellReference = Col(col) + row, DataType = S.CellValues.InlineString, InlineString = new S.InlineString(new S.Text(v)) };
            S.Cell N(int col, int row, double v) => new() { CellReference = Col(col) + row, CellValue = new S.CellValue(v) };
            if (c.Kind == ChartKind.Scatter)
            {
                var h = new S.Row { RowIndex = 1 }; for (int s = 0; s < c.Series.Count; s++) { h.Append(T(s * 2, 1, "X"), T(s * 2 + 1, 1, c.Series[s].Name)); } data.Append(h); int n = c.Series.Count == 0 ? 0 : c.Series.Max(s => s.Values.Count);
                for (int i = 0; i < n; i++) { var r = new S.Row { RowIndex = (uint)(i + 2) }; for (int s = 0; s < c.Series.Count; s++) { r.Append(N(s * 2, i + 2, c.Series[s].XValues?.ElementAtOrDefault(i) ?? i + 1)); if (c.Series[s].Values.ElementAtOrDefault(i) is { } v) r.Append(N(s * 2 + 1, i + 2, v)); } data.Append(r); }
            }
            else
            {
                var h = new S.Row { RowIndex = 1 }; h.Append(T(0, 1, " ")); for (int s = 0; s < c.Series.Count; s++) h.Append(T(s + 1, 1, c.Series[s].Name)); data.Append(h);
                for (int i = 0; i < c.Categories.Count; i++) { var r = new S.Row { RowIndex = (uint)(i + 2) }; r.Append(T(0, i + 2, c.Categories[i])); for (int s = 0; s < c.Series.Count; s++) if (c.Series[s].Values.ElementAtOrDefault(i) is { } v) r.Append(N(s + 1, i + 2, v)); data.Append(r); }
            }
        }
        return ms.ToArray();
    }

    public static string Xml(ChartElement c, Theme th, string workbookRel)
    {
        var sb = new StringBuilder(); string Tx(double size, bool bold, ColorRef col, string font = "+mn-lt") => $"<a:defRPr sz=\"{(int)(size * 100)}\" b=\"{(bold ? 1 : 0)}\">{Solid(col)}<a:latin typeface=\"{font}\"/></a:defRPr>";
        string TxPr(double size, bool bold, ColorRef col) => $"<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr>{Tx(size, bold, col)}</a:pPr><a:endParaRPr lang=\"tr-TR\"/></a:p></c:txPr>";
        string Title(string t, double size, ColorRef col, string font, string rot = "") => $"<c:title><c:tx><c:rich><a:bodyPr{rot}/><a:lstStyle/><a:p><a:pPr>{Tx(size, true, col, font)}</a:pPr><a:r><a:rPr lang=\"tr-TR\" sz=\"{(int)(size * 100)}\" b=\"1\">{Solid(col)}<a:latin typeface=\"{font}\"/></a:rPr><a:t>{X(t)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";
        bool pie = c.Kind is ChartKind.Pie or ChartKind.Doughnut, sc = c.Kind == ChartKind.Scatter; int n = c.Categories.Count; var fmt = X(c.NumberFormat); double fs = c.FontSize;
        sb.Append($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><c:chartSpace xmlns:c=\"{NsC}\" xmlns:a=\"{NsA}\" xmlns:r=\"{NsR}\"><c:date1904 val=\"0\"/><c:roundedCorners val=\"0\"/><c:chart>");
        if (!string.IsNullOrWhiteSpace(c.Title)) sb.Append(Title(c.Title, fs * 1.35, "text", "+mj-lt")); sb.Append($"<c:autoTitleDeleted val=\"{(string.IsNullOrWhiteSpace(c.Title) ? 1 : 0)}\"/><c:plotArea><c:layout/>");
        string tag = c.Kind switch { ChartKind.Column or ChartKind.Bar => "barChart", ChartKind.Line => "lineChart", ChartKind.Pie => "pieChart", ChartKind.Doughnut => "doughnutChart", ChartKind.Area => "areaChart", _ => "scatterChart" }; sb.Append($"<c:{tag}>");
        if (c.Kind is ChartKind.Column or ChartKind.Bar) sb.Append($"<c:barDir val=\"{(c.Kind == ChartKind.Bar ? "bar" : "col")}\"/>");
        if (c.Kind is ChartKind.Column or ChartKind.Bar) sb.Append($"<c:grouping val=\"{(c.Stacked ? c.Percent ? "percentStacked" : "stacked" : "clustered")}\"/>"); else if (c.Kind is ChartKind.Line or ChartKind.Area) sb.Append($"<c:grouping val=\"{(c.Stacked && c.Kind == ChartKind.Area ? c.Percent ? "percentStacked" : "stacked" : "standard")}\"/>"); else if (sc) sb.Append("<c:scatterStyle val=\"lineMarker\"/>");
        bool vary = pie || (c.VaryColors && c.Series.Count == 1 && c.Kind is ChartKind.Column or ChartKind.Bar && c.VaryColors && c.Series.Count == 1); sb.Append($"<c:varyColors val=\"{(vary ? 1 : 0)}\"/>");
        for (int s = 0; s < (pie ? Math.Min(1, c.Series.Count) : c.Series.Count); s++)
        {
            var se = c.Series[s]; var col = c.SeriesColor(s, th); var vc = Col(sc ? s * 2 + 1 : s + 1); int cnt = sc ? se.Values.Count : n;
            sb.Append($"<c:ser><c:idx val=\"{s}\"/><c:order val=\"{s}\"/><c:tx><c:strRef><c:f>Sheet1!${vc}$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>{X(se.Name)}</c:v></c:pt></c:strCache></c:strRef></c:tx>");
            sb.Append(c.Kind switch { ChartKind.Line => $"<c:spPr><a:ln w=\"28575\" cap=\"rnd\">{Solid(col)}<a:round/></a:ln></c:spPr><c:marker><c:symbol val=\"circle\"/><c:size val=\"6\"/><c:spPr>{Solid(col)}<a:ln><a:noFill/></a:ln></c:spPr></c:marker>", ChartKind.Scatter => $"<c:spPr><a:ln w=\"19050\"><a:noFill/></a:ln></c:spPr><c:marker><c:symbol val=\"circle\"/><c:size val=\"9\"/><c:spPr>{Solid(col)}<a:ln><a:noFill/></a:ln></c:spPr></c:marker>", ChartKind.Area => $"<c:spPr>{Solid(c.Stacked ? col : col with { Alpha = col.Alpha * 78 / 100 })}</c:spPr>", _ => pie ? "" : $"<c:spPr>{Solid(col)}</c:spPr>" });
            if (c.Kind is ChartKind.Column or ChartKind.Bar) sb.Append("<c:invertIfNegative val=\"0\"/>");
            if (vary) for (int i = 0; i < n; i++) sb.Append($"<c:dPt><c:idx val=\"{i}\"/>{(pie ? "" : "<c:invertIfNegative val=\"0\"/>")}<c:bubble3D val=\"0\"/><c:spPr>{Solid(c.PointColor(i, th))}{(pie ? $"<a:ln w=\"19050\">{Solid("bg")}</a:ln>" : "")}</c:spPr></c:dPt>");
            if (c.ShowLabels)
            {
                var lc = pie || c.Stacked && c.Kind is ChartKind.Column or ChartKind.Bar && c.Stacked ? (ColorRef)(ColorMath.Contrast((pie ? c.PointColor(0, th) : col).Resolve(th) & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? "#FFFFFF" : "#12151C") : "text";
                string One(ColorRef k) => $"<c:numFmt formatCode=\"{(pie ? "0.#%" : fmt)}\" sourceLinked=\"0\"/><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr>{TxPr(fs, true, k)}{(c.Kind switch { ChartKind.Column or ChartKind.Bar => c.Stacked ? "<c:dLblPos val=\"ctr\"/>" : "<c:dLblPos val=\"outEnd\"/>", ChartKind.Line or ChartKind.Scatter => "<c:dLblPos val=\"t\"/>", ChartKind.Pie => "<c:dLblPos val=\"ctr\"/>", _ => "" })}<c:showLegendKey val=\"0\"/><c:showVal val=\"{(pie ? 0 : 1)}\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"{(pie ? 1 : 0)}\"/><c:showBubbleSize val=\"0\"/>";
                sb.Append("<c:dLbls>"); if (pie) for (int i = 0; i < n; i++) sb.Append($"<c:dLbl><c:idx val=\"{i}\"/>{One(ColorMath.Contrast(c.PointColor(i, th).Resolve(th) & 0xFFFFFF, 0xFFFFFF) >= 2.6 ? "#FFFFFF" : "#12151C")}</c:dLbl>"); sb.Append(One(lc)); if (pie) sb.Append("<c:showLeaderLines val=\"0\"/>"); sb.Append("</c:dLbls>");
            }
            string Num(string f, IEnumerable<double?> v) { var l = v.ToList(); return $"<c:numRef><c:f>{f}</c:f><c:numCache><c:formatCode>{fmt}</c:formatCode><c:ptCount val=\"{l.Count}\"/>{string.Concat(l.Select((x, i) => x is { } q ? $"<c:pt idx=\"{i}\"><c:v>{D(q)}</c:v></c:pt>" : ""))}</c:numCache></c:numRef>"; }
            if (sc) sb.Append($"<c:xVal>{Num($"Sheet1!${Col(s * 2)}$2:${Col(s * 2)}${cnt + 1}", Enumerable.Range(0, cnt).Select(i => (double?)(se.XValues?.ElementAtOrDefault(i) ?? i + 1)))}</c:xVal><c:yVal>{Num($"Sheet1!${vc}$2:${vc}${cnt + 1}", se.Values)}</c:yVal><c:smooth val=\"0\"/>");
            else { sb.Append($"<c:cat><c:strRef><c:f>Sheet1!$A$2:$A${n + 1}</c:f><c:strCache><c:ptCount val=\"{n}\"/>{string.Concat(c.Categories.Select((x, i) => $"<c:pt idx=\"{i}\"><c:v>{X(x)}</c:v></c:pt>"))}</c:strCache></c:strRef></c:cat><c:val>{Num($"Sheet1!${vc}$2:${vc}${n + 1}", Enumerable.Range(0, n).Select(i => se.Values.ElementAtOrDefault(i)))}</c:val>"); if (c.Kind == ChartKind.Line) sb.Append($"<c:smooth val=\"{(c.Smooth ? 1 : 0)}\"/>"); }
            sb.Append("</c:ser>");
        }
        switch (c.Kind)
        {
            case ChartKind.Column or ChartKind.Bar: sb.Append($"<c:gapWidth val=\"{Math.Clamp(c.GapWidth, 0, 500)}\"/>{(c.Stacked ? "<c:overlap val=\"100\"/>" : "<c:overlap val=\"-5\"/>")}<c:axId val=\"111\"/><c:axId val=\"222\"/>"); break;
            case ChartKind.Line: sb.Append("<c:marker val=\"1\"/><c:axId val=\"111\"/><c:axId val=\"222\"/>"); break; case ChartKind.Pie: sb.Append("<c:firstSliceAng val=\"0\"/>"); break; case ChartKind.Doughnut: sb.Append("<c:firstSliceAng val=\"0\"/><c:holeSize val=\"58\"/>"); break; default: sb.Append("<c:axId val=\"111\"/><c:axId val=\"222\"/>"); break;
        }
        sb.Append($"</c:{tag}>");
        if (!pie)
        {
            bool bar = c.Kind == ChartKind.Bar; string line = $"<c:spPr><a:ln w=\"9525\">{Solid(c.TextColor with { Alpha = c.TextColor.Alpha * 55 / 100 })}</a:ln></c:spPr>", del = $"<c:delete val=\"{(c.ShowAxes ? 0 : 1)}\"/>", grid = $"<c:majorGridlines><c:spPr><a:ln w=\"9525\">{Solid(c.TextColor with { Alpha = c.TextColor.Alpha * 22 / 100 })}</a:ln></c:spPr></c:majorGridlines>";
            string xt = string.IsNullOrWhiteSpace(bar ? c.YTitle : c.XTitle) ? "" : Title((bar ? c.YTitle : c.XTitle)!, fs, c.TextColor, "+mn-lt", bar ? " rot=\"-5400000\" vert=\"horz\"" : ""), yt = string.IsNullOrWhiteSpace(bar ? c.XTitle : c.YTitle) ? "" : Title((bar ? c.XTitle : c.YTitle)!, fs, c.TextColor, "+mn-lt", bar ? "" : " rot=\"-5400000\" vert=\"horz\"");
            var scale = $"<c:scaling><c:orientation val=\"minMax\"/>{(c.YMax is { } mx ? $"<c:max val=\"{D(mx)}\"/>" : "")}{(c.YMin is { } mn ? $"<c:min val=\"{D(mn)}\"/>" : "")}</c:scaling>";
            if (sc) sb.Append($"<c:valAx><c:axId val=\"111\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling>{del}<c:axPos val=\"b\"/>{xt}<c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>{line}{TxPr(fs, false, c.TextColor)}<c:crossAx val=\"222\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"midCat\"/></c:valAx>");
            else sb.Append($"<c:catAx><c:axId val=\"111\"/><c:scaling><c:orientation val=\"{(bar ? "maxMin" : "minMax")}\"/></c:scaling>{del}<c:axPos val=\"{(bar ? "l" : "b")}\"/>{xt}<c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>{line}{TxPr(fs, false, c.TextColor)}<c:crossAx val=\"222\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>");
            sb.Append($"<c:valAx><c:axId val=\"222\"/>{scale}{del}<c:axPos val=\"{(bar ? "b" : "l")}\"/>{(c.ShowGrid ? grid : "")}{yt}<c:numFmt formatCode=\"{(c.Percent && c.Stacked ? "0%" : fmt)}\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/><c:spPr><a:ln><a:noFill/></a:ln></c:spPr>{TxPr(fs, false, c.TextColor)}<c:crossAx val=\"111\"/><c:crosses val=\"{(bar ? "max" : "autoZero")}\"/><c:crossBetween val=\"{(c.Kind is ChartKind.Area or ChartKind.Scatter ? "midCat" : "between")}\"/></c:valAx>");
        }
        sb.Append("<c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr></c:plotArea>");
        if (c.Legend != LegendPos.None) sb.Append($"<c:legend><c:legendPos val=\"{c.Legend switch { LegendPos.Right => "r", LegendPos.Top => "t", _ => "b" }}\"/><c:overlay val=\"0\"/>{TxPr(fs, false, c.TextColor)}</c:legend>");
        sb.Append($"<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr>{TxPr(fs, false, c.TextColor)}<c:externalData r:id=\"{workbookRel}\"><c:autoUpdate val=\"0\"/></c:externalData></c:chartSpace>");
        return sb.ToString();
    }
}
