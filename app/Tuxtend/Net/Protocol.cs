using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Tuxtend.Net;

/// <summary>
/// Python sürümüyle aynı tel protokolü:
///   receiver -> sender : tek satır JSON  {"w":1920,"h":1080}\n
///   sender -> receiver : "TUXT" + uint32 (big-endian) uzunluk + JPEG baytları, tekrar tekrar
///   sender, UDP 47801'e her saniye {"app":"tuxtend","port":47800,"name":"PC"} yayınlar
/// </summary>
public static class Protocol
{
    public static readonly byte[] Magic = "TUXT"u8.ToArray();
    public const int DefaultPort = 47800;
    public const int DiscoveryPort = 47801;
    public const int MaxFrameBytes = 64 << 20;

    /// <summary>V: alıcının desteklediği protokol sürümü (Python alıcı göndermez = 1).</summary>
    public record Hello(int W, int H, int V);

    public static byte[] EncodeHello(int w, int h) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { w, h, v = FrameCodec.Version }) + "\n");

    public static Hello ReadHello(Stream s)
    {
        var line = new List<byte>(64);
        while (true)
        {
            int b = s.ReadByte();
            if (b < 0) throw new IOException("bağlantı kapandı");
            if (b == '\n') break;
            line.Add((byte)b);
            if (line.Count > 4096) throw new InvalidDataException("geçersiz el sıkışma");
        }
        using var doc = JsonDocument.Parse(line.ToArray());
        int Get(string k) => doc.RootElement.TryGetProperty(k, out var v) && v.TryGetInt32(out var i) ? i : 0;
        return new Hello(Get("w"), Get("h"), Math.Max(1, Get("v")));
    }

    public static void WriteHeader(Span<byte> header8, int length)
    {
        Magic.CopyTo(header8);
        BinaryPrimitives.WriteUInt32BigEndian(header8[4..], (uint)length);
    }

    /// <summary>Bir kare okur (buf yeniden kullanılır). striped: TUX2 şeritli kare mi.</summary>
    public static int ReadFrame(Stream s, ref byte[] buf, out bool striped)
    {
        Span<byte> hdr = stackalloc byte[8];
        s.ReadExactly(hdr);
        striped = hdr[..4].SequenceEqual(FrameCodec.Magic2);
        if (!striped && !hdr[..4].SequenceEqual(Magic)) throw new InvalidDataException("geçersiz veri");
        int len = (int)BinaryPrimitives.ReadUInt32BigEndian(hdr[4..]);
        if (len <= 0 || len > MaxFrameBytes) throw new InvalidDataException("geçersiz kare boyu");
        if (buf.Length < len) buf = new byte[Math.Max(len, buf.Length * 2)];
        s.ReadExactly(buf, 0, len);
        return len;
    }

    public static void Tune(Socket sock, bool sender)
    {
        sock.NoDelay = true;
        // Küçük tampon = düşük gecikme. Büyük tampon Wi-Fi gibi yavaş bağlantılarda saniyelerce
        // eski kare biriktirip görüntüyü geride bırakıyordu; şimdi kare hızı bağlantıya kendiliğinden uyar.
        if (sender) sock.SendBufferSize = 256 << 10;
        else sock.ReceiveBufferSize = 256 << 10;
    }
}
