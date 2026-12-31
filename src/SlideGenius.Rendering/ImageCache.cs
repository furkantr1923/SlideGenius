using System.Collections.Concurrent;
using SkiaSharp;
using SlideGenius.Core.Model;

namespace SlideGenius.Rendering;

public interface IMediaResolver { string? GetPath(MediaAsset asset); }

/// <summary>Görsel önbelleği. Büyük fotoğraflar ekranda küçültülmüş, dışa aktarımda istenen çözünürlükte açılır.</summary>
public sealed class ImageCache(IMediaResolver media)
{
    sealed class Item { public SKImage? Image; public SKPicture? Vector; public SKSize Size; public long Bytes; public long Used; }
    readonly ConcurrentDictionary<(string, int), Lazy<Item?>> _c = new(); long _tick;
    public const int ScreenMax = 1920; const long Budget = 600L << 20;
    public IMediaResolver Media => media;

    Item? Get(MediaAsset a, int max)
    {
        var path = media.GetPath(a); if (path == null) return null;
        var it = _c.GetOrAdd((a.Id + a.Sha256, a.Ext == "svg" ? 0 : max), _ => new Lazy<Item?>(() => Load(path, a.Ext, max))).Value; if (it != null) it.Used = Interlocked.Increment(ref _tick); return it;
    }
    static Item? Load(string path, string ext, int max)
    {
        try
        {
            if (ext == "svg") { var svg = new Svg.Skia.SKSvg(); var pic = svg.Load(path); return pic == null ? null : new() { Vector = pic, Size = new(pic.CullRect.Width, pic.CullRect.Height) }; }
            using var codec = SKCodec.Create(path); if (codec == null) return null; var info = codec.Info; bool swap = codec.EncodedOrigin is >= SKEncodedOrigin.LeftTop; int big = Math.Max(info.Width, info.Height);
            var size = swap ? new SKSize(info.Height, info.Width) : new SKSize(info.Width, info.Height);
            if (big <= max && codec.EncodedOrigin == SKEncodedOrigin.TopLeft && max > ScreenMax) { using var d = SKData.Create(path); var im = SKImage.FromEncodedData(d); return new() { Image = im, Size = size, Bytes = 4L * info.Width * info.Height }; }
            var dec = new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
            if (big > max * 2) { var sc = codec.GetScaledDimensions(max / (float)big); if (sc.Width > 0) dec = new(sc.Width, sc.Height, dec.ColorType, dec.AlphaType); }
            var bmp = new SKBitmap(dec); var rr = codec.GetPixels(dec, bmp.GetPixels()); if (rr is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) { bmp.Dispose(); return null; }
            bmp = Orient(bmp, codec.EncodedOrigin); int b2 = Math.Max(bmp.Width, bmp.Height);
            if (b2 > max) { double k = (double)max / b2; var r = bmp.Resize(new SKImageInfo(Math.Max(1, (int)(bmp.Width * k)), Math.Max(1, (int)(bmp.Height * k)), bmp.ColorType, bmp.AlphaType), SKFilterQuality.High); if (r != null) { bmp.Dispose(); bmp = r; } }
            bmp.SetImmutable(); return new() { Image = SKImage.FromBitmap(bmp), Size = size, Bytes = bmp.ByteCount };
        }
        catch (Exception) { return null; }
    }
    static SKBitmap Orient(SKBitmap b, SKEncodedOrigin o)
    {
        if (o is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return b; bool swap = o >= SKEncodedOrigin.LeftTop; var r = new SKBitmap(swap ? b.Height : b.Width, swap ? b.Width : b.Height, b.ColorType, b.AlphaType);
        using (var c = new SKCanvas(r))
        {
            switch (o)
            {
                case SKEncodedOrigin.TopRight: c.Scale(-1, 1, r.Width / 2f, 0); break; case SKEncodedOrigin.BottomRight: c.RotateDegrees(180, r.Width / 2f, r.Height / 2f); break; case SKEncodedOrigin.BottomLeft: c.Scale(1, -1, 0, r.Height / 2f); break;
                case SKEncodedOrigin.RightTop: c.Translate(r.Width, 0); c.RotateDegrees(90); break; case SKEncodedOrigin.LeftBottom: c.Translate(0, r.Height); c.RotateDegrees(270); break;
                case SKEncodedOrigin.LeftTop: c.RotateDegrees(90); c.Scale(1, -1); break; default: c.Translate(r.Width, r.Height); c.RotateDegrees(-90); c.Scale(1, -1); break;
            }
            c.DrawBitmap(b, 0, 0);
        }
        b.Dispose(); return r;
    }
    public bool IsMissing(MediaAsset a) => media.GetPath(a) == null;
    public SKSize? SizeOf(MediaAsset a) => Get(a, ScreenMax)?.Size;
    /// <summary>Kırpılmış görseli hedef dikdörtgene çizer; çizilemezse false.</summary>
    public bool Draw(SKCanvas c, MediaAsset a, SKRect dst, double cl, double ct, double cr, double cb, SKPaint? p, int max = ScreenMax)
    {
        var it = Get(a, max); if (it == null) return false; float fw = (float)Math.Max(.001, 1 - cl - cr), fh = (float)Math.Max(.001, 1 - ct - cb);
        if (it.Vector != null)
        {
            c.Save(); c.ClipRect(dst, SKClipOperation.Intersect, true); float sx = dst.Width / (it.Size.Width * fw), sy = dst.Height / (it.Size.Height * fh);
            c.Translate(dst.Left - (float)cl * it.Size.Width * sx, dst.Top - (float)ct * it.Size.Height * sy); c.Scale(sx, sy); c.Translate(-it.Vector.CullRect.Left, -it.Vector.CullRect.Top); if (p != null) c.DrawPicture(it.Vector, p); else c.DrawPicture(it.Vector); c.Restore(); return true;
        }
        if (it.Image == null) return false; float w = it.Image.Width, h = it.Image.Height; var src = new SKRect((float)cl * w, (float)ct * h, (float)(1 - cr) * w, (float)(1 - cb) * h);
        using var q = p?.Clone() ?? new SKPaint(); q.IsAntialias = true; q.FilterQuality = SKFilterQuality.High; if (cl == 0 && ct == 0 && cr == 0 && cb == 0) c.DrawImage(it.Image, dst, q); else c.DrawImage(it.Image, src, dst, q);
        if (_c.Count > 40) Trim(); return true;
    }
    void Trim()
    {
        long sum = _c.Values.Where(v => v.IsValueCreated).Sum(v => v.Value?.Bytes ?? 0); if (sum < Budget) return;
        foreach (var kv in _c.Where(k => k.Value.IsValueCreated && k.Value.Value != null).OrderBy(k => k.Value.Value!.Used).ToList()) { if (sum < Budget * .7) break; if (_c.TryRemove(kv.Key, out var v)) sum -= v.Value?.Bytes ?? 0; }
    }
    public void Invalidate(string assetId) { foreach (var k in _c.Keys.Where(k => k.Item1.StartsWith(assetId)).ToList()) _c.TryRemove(k, out _); }
    public void Clear() => _c.Clear();
}
