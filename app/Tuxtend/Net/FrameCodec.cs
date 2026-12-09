using System.Buffers.Binary;
using SkiaSharp;

namespace Tuxtend.Net;

/// <summary>
/// Protokol v2 karesi ("TUX2"): görüntü yatay şeritlere bölünür, her şerit ayrı JPEG olarak
/// paralel kodlanır/çözülür. Değişmeyen şeritler hiç gönderilmez (uzunluk 0).
///
///   "TUX2" | uint32 yük uzunluğu | uint16 genişlik | uint16 yükseklik | uint16 şerit yüksekliği |
///   uint16 şerit sayısı | (uint32 jpeg uzunluğu | jpeg) × şerit sayısı
///
/// Eski alıcılar (Python) "v" göndermez; onlara tek parça "TUXT" JPEG gider.
/// </summary>
public static class FrameCodec
{
    public static readonly byte[] Magic2 = "TUX2"u8.ToArray();
    public const int Version = 2;

    public static int StripHeight(int height)
    {
        // Çekirdek sayısının ~2 katı şerit; 4:2:0 JPEG blokları (16 px) ile hizalı
        int n = Math.Clamp(Environment.ProcessorCount * 2, 4, 24);
        int h = (height + n - 1) / n;
        return Math.Max(16, (h + 15) / 16 * 16);
    }
}

/// <summary>Gönderici tarafı: BGRA kareyi şeritlere bölüp kodlar.</summary>
public sealed unsafe class StripEncoder : IDisposable
{
    private byte[] _prev = [];
    private int _w, _h;
    private bool _forceFull = true;
    private SKJpegEncoderOptions _opts;
    private byte[] _out = new byte[1 << 20];
    private int _quality;

    public StripEncoder(int quality) => Quality = quality;

    /// <summary>JPEG kalitesi; yayın sırasında değiştirilebilir (otomatik kalite).</summary>
    public int Quality
    {
        get => _quality;
        set
        {
            _quality = Math.Clamp(value, 1, 100);
            _opts = new SKJpegEncoderOptions(_quality, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore);
        }
    }

    /// <summary>Bir sonraki kareyi tamamen gönder (yeni bağlantı).</summary>
    public void Reset() => _forceFull = true;

    /// <summary>
    /// Kareyi kodlar. Dönen bellek bir sonraki Encode çağrısına kadar geçerlidir.
    /// Hiç değişiklik yoksa ve keepAlive=false ise boş döner.
    /// </summary>
    public ReadOnlyMemory<byte> Encode(byte* pixels, int w, int h, bool keepAlive, out int changedStrips)
    {
        int stride = w * 4;
        if (w != _w || h != _h)
        {
            _w = w; _h = h;
            _prev = new byte[stride * h];
            _forceFull = true;
        }
        int bandH = FrameCodec.StripHeight(h);
        int n = (h + bandH - 1) / bandH;
        var parts = new SKData?[n];
        bool full = _forceFull;

        fixed (byte* prev = _prev)
        {
            byte* prevP = prev;
            Parallel.For(0, n, i =>
            {
                int y0 = i * bandH, bh = Math.Min(bandH, h - y0);
                long off = (long)y0 * stride, len = (long)bh * stride;
                var cur = new ReadOnlySpan<byte>(pixels + off, (int)len);
                var old = new Span<byte>(prevP + off, (int)len);
                if (!full && cur.SequenceEqual(old)) return;
                cur.CopyTo(old);
                using var pm = new SKPixmap(new SKImageInfo(w, bh, SKColorType.Bgra8888, SKAlphaType.Opaque),
                    (nint)(pixels + off), stride);
                parts[i] = pm.Encode(_opts);
            });
        }
        _forceFull = false;

        changedStrips = parts.Count(p => p != null);
        if (changedStrips == 0 && !keepAlive) return ReadOnlyMemory<byte>.Empty;

        int total = 8 + 8 + n * 4 + parts.Sum(p => (int)(p?.Size ?? 0));
        if (_out.Length < total) _out = new byte[total * 2];
        var o = _out.AsSpan();
        FrameCodec.Magic2.CopyTo(o);
        BinaryPrimitives.WriteUInt32BigEndian(o[4..], (uint)(total - 8));
        BinaryPrimitives.WriteUInt16BigEndian(o[8..], (ushort)w);
        BinaryPrimitives.WriteUInt16BigEndian(o[10..], (ushort)h);
        BinaryPrimitives.WriteUInt16BigEndian(o[12..], (ushort)bandH);
        BinaryPrimitives.WriteUInt16BigEndian(o[14..], (ushort)n);
        int pos = 16;
        foreach (var p in parts)
        {
            int len = (int)(p?.Size ?? 0);
            BinaryPrimitives.WriteUInt32BigEndian(o[pos..], (uint)len);
            pos += 4;
            if (p != null)
            {
                p.AsSpan().CopyTo(o[pos..]);
                pos += len;
                p.Dispose();
            }
        }
        return _out.AsMemory(0, total);
    }

    public void Dispose() { }
}

/// <summary>Alıcı tarafı: TUX2 (şeritli) ve TUXT (tek JPEG) karelerini kalıcı bir tuvale çözer.</summary>
public sealed unsafe class StripDecoder
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>Son tam görüntü, BGRA.</summary>
    public byte[] Canvas { get; private set; } = [];

    private void Ensure(int w, int h)
    {
        if (w == Width && h == Height) return;
        Width = w; Height = h;
        Canvas = new byte[w * h * 4];
    }

    /// <summary>Tek parça JPEG (eski protokol).</summary>
    public bool DecodeSingle(ReadOnlySpan<byte> jpeg)
    {
        using var data = SKData.CreateCopy(jpeg);
        using var img = SKImage.FromEncodedData(data);
        if (img is null) return false;
        Ensure(img.Width, img.Height);
        fixed (byte* p = Canvas)
            return img.ReadPixels(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Opaque),
                (nint)p, Width * 4, 0, 0);
    }

    /// <summary>Şeritli kare. Dönüş: en az bir şerit değiştiyse true.</summary>
    public bool DecodeStrips(byte[] payload, int length)
    {
        var s = payload.AsSpan(0, length);
        int w = BinaryPrimitives.ReadUInt16BigEndian(s);
        int h = BinaryPrimitives.ReadUInt16BigEndian(s[2..]);
        int bandH = BinaryPrimitives.ReadUInt16BigEndian(s[4..]);
        int n = BinaryPrimitives.ReadUInt16BigEndian(s[6..]);
        if (w == 0 || h == 0 || bandH == 0 || n == 0) throw new InvalidDataException("geçersiz şerit başlığı");
        Ensure(w, h);

        var offsets = new (int Pos, int Len)[n];
        int pos = 8;
        for (int i = 0; i < n; i++)
        {
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(s[pos..]);
            pos += 4;
            if (len < 0 || pos + len > length) throw new InvalidDataException("geçersiz şerit");
            offsets[i] = (pos, len);
            pos += len;
        }
        if (offsets.All(o => o.Len == 0)) return false;

        int stride = w * 4;
        fixed (byte* canvas = Canvas)
        fixed (byte* src = payload)
        {
            byte* c = canvas, sp = src;
            Parallel.For(0, n, i =>
            {
                var (p, len) = offsets[i];
                if (len == 0) return;
                int y0 = i * bandH;
                if (y0 >= h) return;
                int bh = Math.Min(bandH, h - y0);
                using var data = SKData.CreateCopy((nint)(sp + p), (ulong)len);
                using var img = SKImage.FromEncodedData(data);
                if (img is null) return;
                img.ReadPixels(new SKImageInfo(w, bh, SKColorType.Bgra8888, SKAlphaType.Opaque),
                    (nint)(c + (long)y0 * stride), stride, 0, 0);
            });
        }
        return true;
    }
}
