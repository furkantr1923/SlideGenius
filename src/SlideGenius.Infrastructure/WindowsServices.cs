using System.Diagnostics;
using System.Runtime.Versioning;
using SkiaSharp;
using SlideGenius.Rendering;

namespace SlideGenius.Infrastructure;

/// <summary>Windows yazıcılarına baskı. Sayfayı önizlemeyle aynı PageComposer çizer.</summary>
public static class PrintService
{
    public static bool Available => OperatingSystem.IsWindows();
    public static (List<string> Names, string? Default) Printers() { if (!OperatingSystem.IsWindows()) return ([], null); try { return Win(); } catch { return ([], null); } [SupportedOSPlatform("windows")] static (List<string>, string?) Win() { var l = System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>().ToList(); var d = new System.Drawing.Printing.PrinterSettings().PrinterName; return (l, l.Contains(d) ? d : l.FirstOrDefault()); } }
    public static void Print(PageComposer pc, PageOptions o, string printer, int copies, string title, string? toFile = null) { if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Yazdırma yalnız Windows'ta çalışır."); Win(pc, o, printer, copies, title, toFile); }
    [SupportedOSPlatform("windows")]
    static void Win(PageComposer pc, PageOptions o, string printer, int copies, string title, string? toFile)
    {
        using var doc = new System.Drawing.Printing.PrintDocument { DocumentName = title, PrintController = new System.Drawing.Printing.StandardPrintController() }; doc.PrinterSettings.PrinterName = printer; if (!doc.PrinterSettings.IsValid) throw new InvalidOperationException("Yazıcı bulunamadı veya kullanılamıyor."); doc.PrinterSettings.Copies = (short)Math.Clamp(copies, 1, 99); if (toFile != null) { doc.PrinterSettings.PrintToFile = true; doc.PrinterSettings.PrintFileName = toFile; }
        var want = o.Paper switch { PaperKind.A5 => System.Drawing.Printing.PaperKind.A5, PaperKind.A3 => System.Drawing.Printing.PaperKind.A3, PaperKind.Letter => System.Drawing.Printing.PaperKind.Letter, _ => System.Drawing.Printing.PaperKind.A4 }; foreach (System.Drawing.Printing.PaperSize s in doc.PrinterSettings.PaperSizes) if (s.Kind == want) { doc.DefaultPageSettings.PaperSize = s; break; } doc.DefaultPageSettings.Landscape = o.Landscape; doc.DefaultPageSettings.Margins = new(0, 0, 0, 0); int page = 0;
        doc.PrintPage += (_, e) =>
        {
            var (w, h) = pc.PageSize; const float k = 200 / 72f; using var bmp = new SKBitmap((int)(w * k), (int)(h * k), SKColorType.Bgra8888, SKAlphaType.Premul); using (var c = new SKCanvas(bmp)) { c.Scale(k); pc.DrawPage(c, page); } using var g = new System.Drawing.Bitmap(bmp.Width, bmp.Height, bmp.RowBytes, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bmp.GetPixels());
            var b = e.PageBounds; double f = Math.Min(b.Width / w, b.Height / h); e.Graphics!.DrawImage(g, (float)((b.Width - w * f) / 2) - e.PageSettings.HardMarginX, (float)((b.Height - h * f) / 2) - e.PageSettings.HardMarginY, (float)(w * f), (float)(h * f)); e.HasMorePages = ++page < pc.PageCount;
        };
        doc.Print();
    }
}
public static class SystemTools
{
    /// <summary>EMF/WMF çizimini Windows'un kendi motoruyla PNG'ye çevirir.</summary>
    public static byte[]? MetafileToPng(byte[] d) { if (!OperatingSystem.IsWindows()) return null; try { return Win(d); } catch { return null; } [SupportedOSPlatform("windows")] static byte[] Win(byte[] d) { using var ms = new MemoryStream(d); using var m = System.Drawing.Image.FromStream(ms); double k = Math.Min(4, 1600.0 / Math.Max(m.Width, m.Height)); using var b = new System.Drawing.Bitmap((int)Math.Max(1, m.Width * k), (int)Math.Max(1, m.Height * k)); using (var g = System.Drawing.Graphics.FromImage(b)) g.DrawImage(m, 0, 0, b.Width, b.Height); using var o = new MemoryStream(); b.Save(o, System.Drawing.Imaging.ImageFormat.Png); return o.ToArray(); } }
    public static string? FindLibreOffice() { foreach (var p in new[] { Environment.GetEnvironmentVariable("SLIDEGENIUS_SOFFICE"), @"C:\Program Files\LibreOffice\program\soffice.exe", @"C:\Program Files (x86)\LibreOffice\program\soffice.exe", "/usr/bin/soffice" }) if (p != null && File.Exists(p)) return p; return null; }
    /// <summary>Eski .ppt dosyasını kuruluysa LibreOffice ile .pptx'e çevirir.</summary>
    public static async Task<string> ConvertPptAsync(string ppt, string outDir, CancellationToken ct = default)
    {
        var so = FindLibreOffice() ?? throw new NotSupportedException("Eski .ppt dosyasını açmak için bilgisayarda LibreOffice kurulu olmalı. İsterseniz dosyayı PowerPoint'te .pptx olarak kaydedip yeniden deneyin."); Directory.CreateDirectory(outDir); var si = new ProcessStartInfo(so) { UseShellExecute = false, CreateNoWindow = true }; foreach (var a in new[] { "--headless", "--norestore", "--convert-to", "pptx", "--outdir", outDir, ppt }) si.ArgumentList.Add(a);
        using var p = Process.Start(si)!; using var t = CancellationTokenSource.CreateLinkedTokenSource(ct); t.CancelAfter(TimeSpan.FromMinutes(2)); await p.WaitForExitAsync(t.Token); var o = Path.Combine(outDir, Path.GetFileNameWithoutExtension(ppt) + ".pptx"); return File.Exists(o) ? o : throw new InvalidDataException("PPT dosyası dönüştürülemedi.");
    }
    public static void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { } }
    public static void Reveal(string file) { try { if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{file}\""); else Open(Path.GetDirectoryName(file)!); } catch { } }
    /// <summary>Birlikte gelen yazı tiplerini kullanıcı hesabına kurar; PowerPoint de görür.</summary>
    public static int InstallFonts(IEnumerable<string> files)
    {
        if (!OperatingSystem.IsWindows()) return 0; return Win(files); [SupportedOSPlatform("windows")] static int Win(IEnumerable<string> files) { var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"); Directory.CreateDirectory(dir); using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\Fonts"); int n = 0; foreach (var f in files) { var d = Path.Combine(dir, Path.GetFileName(f)); try { if (!File.Exists(d)) File.Copy(f, d); using var t = SKTypeface.FromFile(d); if (t == null) continue; k.SetValue($"{t.FamilyName}{(t.IsBold ? " Bold" : "")}{(t.IsItalic ? " Italic" : "")} (TrueType)", d); AddFontResource(d); n++; } catch (IOException) { } } return n; }
    }
    [System.Runtime.InteropServices.DllImport("gdi32.dll", EntryPoint = "AddFontResourceW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int AddFontResource(string f);
}
