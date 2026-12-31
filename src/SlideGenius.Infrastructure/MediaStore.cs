using System.Security.Cryptography;
using SkiaSharp;
using SlideGenius.Core.Model;
using SlideGenius.Pptx;
using SlideGenius.Rendering;

namespace SlideGenius.Infrastructure;

/// <summary>
/// Projenin medya deposu. Dosyalar içerik özetiyle adlandırılır; aynı dosya iki kez kopyalanmaz.
/// </summary>
public sealed class MediaStore : IMediaResolver, IMediaSink
{
    public static readonly string[] ImageExt = ["jpg", "jpeg", "png", "webp", "bmp", "gif", "svg", "tif", "tiff", "heic", "heif"];
    public static readonly string[] VideoExt = ["mp4", "m4v", "mov", "wmv", "avi", "webm", "mkv", "mpg", "mpeg"];
    public static readonly string[] AudioExt = ["mp3", "wav", "m4a", "aac", "flac", "ogg", "wma"];
    public string Dir { get; } readonly Presentation _doc; public Presentation Doc => _doc;
    public MediaStore(AppPaths p, Presentation doc) { _doc = doc; Dir = Path.Combine(p.Workspace, San(doc.Id)); Directory.CreateDirectory(Dir); }
    static string San(string id) => new(id.Where(char.IsAsciiLetterOrDigit).Take(64).ToArray());
    public static MediaKind KindOf(string file) { var e = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(); return ImageExt.Contains(e) ? MediaKind.Image : VideoExt.Contains(e) ? MediaKind.Video : AudioExt.Contains(e) ? MediaKind.Audio : MediaKind.Other; }
    public string StorePath(MediaAsset a) => Path.Combine(Dir, $"{a.Sha256}.{a.Ext}");
    public string? GetPath(MediaAsset a) { if (a.Sha256.Length > 0) { var p = StorePath(a); if (File.Exists(p)) return p; } return a.LinkedPath != null && File.Exists(a.LinkedPath) ? a.LinkedPath : null; }

    public MediaAsset AddFile(string path, bool link = false)
    {
        var kind = KindOf(path); if (kind == MediaKind.Other) throw new NotSupportedException($"Desteklenmeyen dosya türü: {Path.GetExtension(path)}"); if (link && kind != MediaKind.Image) return AddLink(path, kind);
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); return Add(f, Path.GetFileName(path), kind);
    }
    public MediaAsset AddLink(string path, MediaKind kind) { var a = _doc.Media.FirstOrDefault(m => m.LinkedPath == path) ?? new MediaAsset { FileName = Path.GetFileName(path), Kind = kind, Ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(), LinkedPath = path, Size = File.Exists(path) ? new FileInfo(path).Length : 0 }; if (!_doc.Media.Contains(a)) _doc.Media.Add(a); return a; }
    public MediaAsset Add(Stream data, string fileName, MediaKind kind)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant(); if (ext.Length == 0 || !ext.All(char.IsAsciiLetterOrDigit)) ext = kind switch { MediaKind.Image => "png", MediaKind.Video => "mp4", _ => "bin" }; var tmp = Path.Combine(Dir, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            string hash; long size; using (var o = File.Create(tmp)) using (var sha = SHA256.Create()) { using (var cs = new CryptoStream(o, sha, CryptoStreamMode.Write, true)) data.CopyTo(cs); hash = Convert.ToHexString(sha.Hash!).ToLowerInvariant(); size = o.Length; }
            int w = 0, h = 0;
            if (kind == MediaKind.Image)
            {
                if (ext is "tif" or "tiff" or "heic" or "heif") { var png = ConvertToPng(tmp, ext); File.Delete(tmp); File.Move(png, tmp); ext = "png"; using var s = File.OpenRead(tmp); hash = Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); size = s.Length; }
                if (ext == "svg") { using var svg = new Svg.Skia.SKSvg(); var pic = svg.Load(tmp) ?? throw new InvalidDataException("SVG dosyası okunamadı."); w = (int)Math.Ceiling(pic.CullRect.Width); h = (int)Math.Ceiling(pic.CullRect.Height); }
                else { using var c = SKCodec.Create(tmp) ?? throw new InvalidDataException("Görsel dosyası bozuk veya desteklenmiyor."); w = c.Info.Width; h = c.Info.Height; if (c.EncodedOrigin >= SKEncodedOrigin.LeftTop) (w, h) = (h, w); }
            }
            var ex = _doc.Media.FirstOrDefault(m => m.Sha256 == hash); if (ex != null) { if (!File.Exists(StorePath(ex))) File.Move(tmp, StorePath(ex)); return ex; }
            var a = new MediaAsset { FileName = San2(fileName), Kind = kind, Ext = ext, Sha256 = hash, Size = size, Width = w, Height = h }; var dst = StorePath(a); if (!File.Exists(dst)) File.Move(tmp, dst); _doc.Media.Add(a); return a;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        static string San2(string s) => string.Concat(Path.GetFileName(s.Replace('\\', '/')).Split(Path.GetInvalidFileNameChars()));
    }
    static string ConvertToPng(string src, string ext)
    {
        try { using var i = new ImageMagick.MagickImage(src, new ImageMagick.MagickReadSettings { Format = ext.StartsWith("hei") ? ImageMagick.MagickFormat.Heic : ImageMagick.MagickFormat.Tiff }); i.AutoOrient(); var o = src + ".png"; i.Write(o, ImageMagick.MagickFormat.Png); return o; }
        catch (ImageMagick.MagickException e) { throw new NotSupportedException($"{ext.ToUpperInvariant()} dosyası açılamadı. JPG veya PNG olarak kaydedip yeniden deneyin.", e); }
    }
    /// <summary>Görseli küçültüp yeniden sıkıştırır; yeni medya kaydı döner. Özgün dosya kullanılmıyorsa kayıtta temizlenir.</summary>
    public MediaAsset Compress(MediaAsset a, int maxDim, int quality)
    {
        var path = GetPath(a) ?? throw new FileNotFoundException("Görsel dosyası bulunamadı."); if (a.Ext is "svg" or "gif") return a; using var b0 = SKBitmap.Decode(path) ?? throw new InvalidDataException("Görsel okunamadı."); double k = Math.Min(1, maxDim / (double)Math.Max(b0.Width, b0.Height)); using var b = k < 1 ? b0.Resize(new SKImageInfo((int)(b0.Width * k), (int)(b0.Height * k)), SKFilterQuality.High) : b0.Copy();
        bool alpha = b0.AlphaType != SKAlphaType.Opaque && HasAlpha(b); using var d = b.Encode(alpha ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, quality); if (d.Size >= a.Size) return a; using var s = d.AsStream(); return Add(s, Path.ChangeExtension(a.FileName, alpha ? "png" : "jpg"), MediaKind.Image);
        static bool HasAlpha(SKBitmap b) { for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 64)) for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 64)) if (b.GetPixel(x, y).Alpha < 250) return true; return false; }
    }
    public void Embed(MediaAsset a) { if (a.LinkedPath == null || !File.Exists(a.LinkedPath)) return; using var f = File.OpenRead(a.LinkedPath); a.Sha256 = Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant(); a.Size = f.Length; f.Close(); var d = StorePath(a); if (!File.Exists(d)) File.Copy(a.LinkedPath, d); a.LinkedPath = null; }
    public void Relink(MediaAsset a, string path) { a.LinkedPath = null; using var f = File.OpenRead(path); a.Sha256 = Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant(); a.Size = f.Length; a.Ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(); a.FileName = Path.GetFileName(path); f.Close(); var d = StorePath(a); if (!File.Exists(d)) File.Copy(path, d); }
    public List<MediaAsset> Missing() { var u = _doc.UsedMedia(); return _doc.Media.Where(m => u.Contains(m.Id) && GetPath(m) == null).ToList(); }
}
