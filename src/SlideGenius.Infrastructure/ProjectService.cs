using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkiaSharp;
using SlideGenius.Core.Model;
using SlideGenius.Rendering;

namespace SlideGenius.Infrastructure;

public sealed class ProjectException(string m, Exception? e = null) : Exception(m, e);
public sealed record OpenResult(Presentation Doc, MediaStore Media, List<string> Warnings);
public sealed record VersionInfo(string File, DateTime Time, string Label, int Slides);
public sealed record RecoveryInfo(string File, string Title, DateTime Time, string? OriginalPath, int Slides);

/// <summary>.sgx proje dosyası: bütünlük özetli ZIP; sunum JSON'u, medya ve önizleme içerir.</summary>
public sealed class ProjectService(AppPaths paths, Log log)
{
    public const string Extension = ".sgx"; const long MaxEntry = 4L << 30, MaxJson = 512L << 20; const int KeepVersions = 40;
    sealed class Manifest { public string App { get; set; } = "SlideGenius"; public int Format { get; set; } = Presentation.CurrentFormat; public string Id { get; set; } = ""; public string Title { get; set; } = ""; public int Slides { get; set; } public DateTime Saved { get; set; } public Dictionary<string, string> Files { get; set; } = []; }
    readonly Lock _io = new();

    public void Save(Presentation doc, MediaStore media, string path, byte[]? thumb = null)
    {
        lock (_io)
        {
            doc.Modified = DateTime.UtcNow; var used = doc.UsedMedia(); var json = Encoding.UTF8.GetBytes(Json.To(doc)); var man = new Manifest { Id = doc.Id, Title = doc.Title, Slides = doc.Slides.Count, Saved = doc.Modified }; var tmp = path + ".kaydediliyor"; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.ReadWrite))
                {
                    using (var z = new ZipArchive(fs, ZipArchiveMode.Create, true))
                    {
                        void Put(string n, byte[] d, CompressionLevel l) { man.Files[n] = Convert.ToHexString(SHA256.HashData(d)).ToLowerInvariant(); using var s = z.CreateEntry(n, l).Open(); s.Write(d); }
                        Put("sunum.json", json, CompressionLevel.Optimal); if (thumb != null) Put("onizleme.png", thumb, CompressionLevel.NoCompression);
                        foreach (var a in doc.Media.Where(m => used.Contains(m.Id) && m.LinkedPath == null && m.Sha256.Length > 0).DistinctBy(m => m.Sha256))
                        { var src = media.GetPath(a); if (src == null) continue; var n = $"medya/{a.Sha256}.{a.Ext}"; man.Files[n] = a.Sha256; using var s = z.CreateEntry(n, CompressionLevel.NoCompression).Open(); using var f = File.OpenRead(src); f.CopyTo(s, 1 << 20); }
                        using (var s = z.CreateEntry("manifest.json").Open()) s.Write(JsonSerializer.SerializeToUtf8Bytes(man, Json.Indented));
                    }
                    fs.Flush(true);
                }
                using (var z = ZipFile.OpenRead(tmp)) { using var s = z.GetEntry("sunum.json")!.Open(); if (Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant() != man.Files["sunum.json"]) throw new IOException("Yazılan dosya doğrulanamadı."); }
                if (File.Exists(path)) { var bdir = Path.Combine(paths.Backups, doc.Id); Directory.CreateDirectory(bdir); try { File.Copy(path, Path.Combine(bdir, "onceki.sgx"), true); } catch (IOException e) { log.Error("Yedek kopyalanamadı", e); } }
                File.Move(tmp, path, true);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    public OpenResult Open(string path)
    {
        try { return OpenCore(path); }
        catch (ProjectException) { throw; } catch (FileNotFoundException) { throw new ProjectException("Proje dosyası bulunamadı."); }
        catch (Exception e) when (e is InvalidDataException or JsonException or IOException or NotSupportedException) { log.Error("Proje açılamadı", e); throw new ProjectException("Proje dosyası bozuk veya eksik. Otomatik yedekten geri dönebilirsiniz.", e); }
    }
    OpenResult OpenCore(string path)
    {
        var warn = new List<string>(); using var z = ZipFile.OpenRead(path); var me = z.GetEntry("manifest.json") ?? throw new ProjectException("Bu bir SlideGenius projesi değil (manifest yok)."); var man = JsonSerializer.Deserialize<Manifest>(Read(me, 32 << 20), Json.Options)!; if (man.Format > Presentation.CurrentFormat) throw new ProjectException("Bu proje daha yeni bir SlideGenius sürümüyle kaydedilmiş. Lütfen uygulamayı güncelleyin.");
        foreach (var e in z.Entries) if (!IsSafe(e.FullName)) { log.Error($"Şüpheli arşiv girdisi reddedildi: {e.FullName}"); throw new ProjectException("Proje dosyası güvenli olmayan dosya yolu içeriyor; açılmadı."); }
        var je = z.GetEntry("sunum.json") ?? throw new ProjectException("Projede sunum verisi yok."); var jb = Read(je, MaxJson); if (man.Files.TryGetValue("sunum.json", out var h) && Hash(jb) != h) throw new ProjectException("Bütünlük denetimi başarısız: sunum verisi değişmiş veya bozulmuş."); var doc = Json.From<Presentation>(Encoding.UTF8.GetString(jb)); Repair(doc, warn); var store = new MediaStore(paths, doc);
        foreach (var a in doc.Media.Where(m => m.Sha256.Length > 0))
        {
            if (!a.Sha256.All(char.IsAsciiHexDigit) || !a.Ext.All(char.IsAsciiLetterOrDigit)) { warn.Add($"Geçersiz medya kaydı atlandı: {a.FileName}"); a.Sha256 = ""; continue; } var dst = store.StorePath(a); var e = z.GetEntry($"medya/{a.Sha256}.{a.Ext}"); if (e == null) continue; if (e.Length > MaxEntry) { warn.Add($"{a.FileName} çok büyük, atlandı."); continue; } if (File.Exists(dst) && new FileInfo(dst).Length == e.Length) continue;
            var t = dst + ".tmp"; using (var s = e.Open()) using (var o = File.Create(t)) { using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var buf = new byte[1 << 20]; int n; long tot = 0; while ((n = s.Read(buf)) > 0) { tot += n; if (tot > MaxEntry) throw new InvalidDataException("Medya boyutu sınırı aşıldı."); sha.AppendData(buf, 0, n); o.Write(buf, 0, n); } if (Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant() != a.Sha256) { warn.Add($"{a.FileName} bozulmuş, yüklenmedi."); o.Close(); File.Delete(t); continue; } } File.Move(t, dst, true);
        }
        foreach (var m in store.Missing()) warn.Add($"Eksik medya: {m.FileName}{(m.LinkedPath != null ? $" ({m.LinkedPath})" : "")}"); return new(doc, store, warn);
    }
    static bool IsSafe(string n) => n is "manifest.json" or "sunum.json" or "onizleme.png" || (n.StartsWith("medya/") && !n.Contains("..") && !n.Contains('\\') && n.Count(c => c == '/') == 1 && !n.Contains(':'));
    static byte[] Read(ZipArchiveEntry e, long max) { if (e.Length > max) throw new InvalidDataException("Dosya beklenenden büyük."); using var s = e.Open(); using var ms = new MemoryStream(); var b = new byte[81920]; int n; while ((n = s.Read(b)) > 0) { ms.Write(b, 0, n); if (ms.Length > max) throw new InvalidDataException("Dosya beklenenden büyük."); } return ms.ToArray(); }
    static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    /// <summary>Eksik/tutarsız alanları düzeltir (çift kimlik, sahipsiz animasyon, bozuk tablo).</summary>
    static void Repair(Presentation d, List<string> warn)
    {
        if (d.Slides.Count == 0) d.Slides.Add(new()); if (d.Width < 10 || d.Height < 10) { d.Width = 960; d.Height = 540; } var seen = new HashSet<string>();
        foreach (var s in d.Slides) { if (!seen.Add(s.Id)) s.Id = SlideElement.NewId(); s.Elements.RemoveAll(e => e == null!); var ids = new HashSet<string>(); foreach (var e in s.AllElements()) if (!ids.Add(e.Id)) e.Id = SlideElement.NewId(); s.Animations.RemoveAll(a => s.Elements.All(e => e.Id != a.TargetId)); foreach (var t in s.AllElements().OfType<TableElement>()) if (t.Cells.Count != t.Rows || t.Cells.Any(r => r.Count != t.Cols)) { warn.Add("Bozuk bir tablo onarıldı."); while (t.Cells.Count < t.Rows) t.Cells.Add([]); if (t.Cells.Count > t.Rows) t.Cells.RemoveRange(t.Rows, t.Cells.Count - t.Rows); foreach (var r in t.Cells) { while (r.Count < t.Cols) r.Add(new()); if (r.Count > t.Cols) r.RemoveRange(t.Cols, r.Count - t.Cols); } } }
    }
    public static byte[]? ReadThumbnail(string path) { try { using var z = ZipFile.OpenRead(path); var e = z.GetEntry("onizleme.png"); return e == null ? null : Read(e, 20 << 20); } catch { return null; } }
    public string? BackupOf(string docId) { var f = Path.Combine(paths.Backups, docId, "onceki.sgx"); return File.Exists(f) ? f : null; }
    /// <summary>Bozuk dosyanın yedeğini manifest'teki kimlikle ya da adla arar.</summary>
    public string? FindBackup(string title) { foreach (var f in Directory.EnumerateFiles(paths.Backups, "onceki.sgx", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime)) try { using var z = ZipFile.OpenRead(f); var m = JsonSerializer.Deserialize<Manifest>(Read(z.GetEntry("manifest.json")!, 32 << 20), Json.Options)!; if (m.Title == title || title.Length == 0) return f; } catch { } return null; }

    // ---- kurtarma ----
    sealed class RecoveryFile { public string? OriginalPath { get; set; } public DateTime Time { get; set; } public int Pid { get; set; } public Presentation Doc { get; set; } = new(); }
    string RecPath(string id) => Path.Combine(paths.Recovery, id + ".json.gz");
    /// <summary>Sunumun JSON'unu kurtarma klasörüne yazar; medya çalışma klasöründe durduğu için kopyalanmaz.</summary>
    public void WriteRecovery(string docJson, string id, string? originalPath)
    {
        using var ms = new MemoryStream(); using (var g = new GZipStream(ms, CompressionLevel.Fastest, true)) using (var w = new StreamWriter(g)) w.Write($"{{\"originalPath\":{JsonSerializer.Serialize(originalPath)},\"time\":{JsonSerializer.Serialize(DateTime.UtcNow)},\"pid\":{Environment.ProcessId},\"doc\":{docJson}}}"); lock (_io) SafeFile.WriteAllBytes(RecPath(id), ms.ToArray());
    }
    public void ClearRecovery(string id) { lock (_io) { var f = RecPath(id); if (File.Exists(f)) File.Delete(f); } }
    static RecoveryFile ReadRec(string f) { using var s = File.OpenRead(f); using var g = new GZipStream(s, CompressionMode.Decompress); return JsonSerializer.Deserialize<RecoveryFile>(g, Json.Options)!; }
    public List<RecoveryInfo> FindRecoveries()
    {
        var l = new List<RecoveryInfo>(); foreach (var f in Directory.GetFiles(paths.Recovery, "*.json.gz")) try { var r = ReadRec(f); if (r.Pid != Environment.ProcessId && Alive(r.Pid)) continue; l.Add(new(f, r.Doc.Title, r.Time.ToLocalTime(), r.OriginalPath, r.Doc.Slides.Count)); } catch (Exception e) { log.Error("Kurtarma dosyası okunamadı", e); try { File.Move(f, f + ".bozuk", true); } catch { } } return l.OrderByDescending(r => r.Time).ToList();
        static bool Alive(int pid) { try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName.Contains("SlideGenius", StringComparison.OrdinalIgnoreCase) && pid != Environment.ProcessId; } catch { return false; } }
    }
    public OpenResult OpenRecovery(RecoveryInfo r) { var d = ReadRec(r.File).Doc; var w = new List<string>(); Repair(d, w); var st = new MediaStore(paths, d); foreach (var m in st.Missing()) w.Add($"Eksik medya: {m.FileName}"); return new(d, st, w); }

    // ---- sürüm geçmişi ----
    public void AddVersion(Presentation d, string label)
    {
        var dir = Path.Combine(paths.Versions, d.Id); Directory.CreateDirectory(dir); var json = Encoding.UTF8.GetBytes(Json.To(d)); var h = Hash(json)[..12]; var last = Directory.GetFiles(dir, "*.gz").Order().LastOrDefault(); if (last != null && last.Contains(h)) return; label = string.Concat(label.Split(Path.GetInvalidFileNameChars())).Replace('_', '-'); var f = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{d.Slides.Count}_{h}_{label}.gz");
        using (var ms = new MemoryStream()) { using (var g = new GZipStream(ms, CompressionLevel.Optimal, true)) g.Write(json); SafeFile.WriteAllBytes(f, ms.ToArray()); } var all = Directory.GetFiles(dir, "*.gz").Order().ToList(); while (all.Count > KeepVersions) { File.Delete(all[0]); all.RemoveAt(0); }
    }
    public List<VersionInfo> ListVersions(string id) { var dir = Path.Combine(paths.Versions, id); if (!Directory.Exists(dir)) return []; return Directory.GetFiles(dir, "*.gz").OrderDescending().Select(f => { var p = Path.GetFileNameWithoutExtension(f).Split('_'); return new VersionInfo(f, DateTime.ParseExact(p[0], "yyyyMMddHHmmssfff", null, System.Globalization.DateTimeStyles.AssumeUniversal), p.ElementAtOrDefault(3) ?? "", int.Parse(p[1])); }).ToList(); }
    public Presentation LoadVersion(VersionInfo v) { using var s = File.OpenRead(v.File); using var g = new GZipStream(s, CompressionMode.Decompress); return JsonSerializer.Deserialize<Presentation>(g, Json.Options)!; }
    /// <summary>30 günden eski, sürümü ve kurtarması kalmamış çalışma klasörlerini siler.</summary>
    public void CleanWorkspace() { try { foreach (var d in Directory.GetDirectories(paths.Workspace)) { var id = Path.GetFileName(d); if (Directory.GetLastWriteTime(d) < DateTime.Now.AddDays(-30) && !File.Exists(RecPath(id)) && !Directory.Exists(Path.Combine(paths.Versions, id))) Directory.Delete(d, true); } } catch (Exception e) { log.Error("Çalışma klasörü temizlenemedi", e); } }
    public static byte[] Thumbnail(Presentation d, ImageCache img, int w = 480) { using var b = new SlideRenderer(new RenderContext { Doc = d, Images = img }).Render(d.Slides[0], w); using var e = b.Encode(SKEncodedImageFormat.Png, 90); return e.ToArray(); }
}
