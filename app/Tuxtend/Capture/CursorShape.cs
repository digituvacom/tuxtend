namespace Tuxtend.Capture;

/// <summary>
/// Windows'un gerçek imleç şekli (ok, metin imleci, yeniden boyutlandırma okları...).
/// DXGI'nin üç biçimini, kareye kolayca çizilebilen tek bir BGRA + XOR maskesine çevirir.
/// </summary>
public sealed class CursorShape
{
    public int Width { get; }
    public int Height { get; }
    public int HotX { get; }
    public int HotY { get; }
    /// <summary>BGRA, satır = Width*4. Alfa: 255 = opak, 0 = saydam.</summary>
    private readonly byte[] _bgra;
    /// <summary>true olan pikseller arka planı tersine çevirir (metin imleci gibi).</summary>
    private readonly bool[] _invert;

    private CursorShape(int w, int h, int hx, int hy, byte[] bgra, bool[] invert)
    {
        Width = w; Height = h; HotX = hx; HotY = hy; _bgra = bgra; _invert = invert;
    }

    private const int Monochrome = 1, Color = 2, MaskedColor = 4;

    public static CursorShape? FromDxgi(byte[] buf, int type, int w, int h, int pitch, int hx, int hy)
    {
        if (w <= 0 || h <= 0) return null;
        if (type == Monochrome)
        {
            // Üst yarı AND maskesi, alt yarı XOR maskesi (1 bit/piksel)
            h /= 2;
            var bgra = new byte[w * h * 4];
            var inv = new bool[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int bit = 0x80 >> (x & 7);
                bool and = (buf[y * pitch + x / 8] & bit) != 0;
                bool xor = (buf[(y + h) * pitch + x / 8] & bit) != 0;
                int i = y * w + x;
                if (!and) // opak: siyah ya da beyaz
                {
                    byte c = xor ? (byte)255 : (byte)0;
                    bgra[i * 4] = bgra[i * 4 + 1] = bgra[i * 4 + 2] = c;
                    bgra[i * 4 + 3] = 255;
                }
                else if (xor) inv[i] = true; // ekranı ters çevir
            }
            return new CursorShape(w, h, hx, hy, bgra, inv);
        }
        else
        {
            var bgra = new byte[w * h * 4];
            var inv = new bool[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int s = y * pitch + x * 4, i = y * w + x;
                byte a = buf[s + 3];
                if (type == MaskedColor)
                {
                    // alfa 0 = renk doğrudan; alfa 0xFF = XOR (siyahsa saydam)
                    if (a == 0) { Array.Copy(buf, s, bgra, i * 4, 3); bgra[i * 4 + 3] = 255; }
                    else if ((buf[s] | buf[s + 1] | buf[s + 2]) != 0) inv[i] = true;
                }
                else
                {
                    Array.Copy(buf, s, bgra, i * 4, 4);
                }
            }
            return new CursorShape(w, h, hx, hy, bgra, inv);
        }
    }

    /// <summary>İmleci BGRA kareye (x,y) uç noktası olacak şekilde çizer.</summary>
    public void DrawOnto(byte[] frame, int fw, int fh, int x, int y)
    {
        int ox = x - HotX, oy = y - HotY;
        for (int cy = 0; cy < Height; cy++)
        {
            int fy = oy + cy;
            if ((uint)fy >= (uint)fh) continue;
            for (int cx = 0; cx < Width; cx++)
            {
                int fx = ox + cx;
                if ((uint)fx >= (uint)fw) continue;
                int ci = cy * Width + cx, fi = (fy * fw + fx) * 4;
                if (_invert[ci])
                {
                    frame[fi] = (byte)~frame[fi];
                    frame[fi + 1] = (byte)~frame[fi + 1];
                    frame[fi + 2] = (byte)~frame[fi + 2];
                    continue;
                }
                int a = _bgra[ci * 4 + 3];
                if (a == 0) continue;
                if (a == 255)
                {
                    frame[fi] = _bgra[ci * 4];
                    frame[fi + 1] = _bgra[ci * 4 + 1];
                    frame[fi + 2] = _bgra[ci * 4 + 2];
                }
                else
                {
                    // DXGI renkli imleçler önceden çarpılmış değil: düz alfa karışımı
                    for (int k = 0; k < 3; k++)
                        frame[fi + k] = (byte)((_bgra[ci * 4 + k] * a + frame[fi + k] * (255 - a)) / 255);
                }
            }
        }
    }

    /// <summary>DXGI şekli henüz gelmediyse kullanılan basit ok (Python sürümündeki gibi).</summary>
    public static CursorShape Arrow { get; } = BuildArrow();

    private static CursorShape BuildArrow()
    {
        string[] rows =
        [
            "X           ", "XX          ", "X.X         ", "X..X        ", "X...X       ", "X....X      ",
            "X.....X     ", "X......X    ", "X.......X   ", "X........X  ", "X.....XXXXX ", "X..X..X     ",
            "X.X X..X    ", "XX  X..X    ", "X    X..X   ", "     X..X   ", "      XX    ",
        ];
        int w = rows[0].Length, h = rows.Length;
        var bgra = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            char c = rows[y][x];
            if (c == ' ') continue;
            byte v = c == '.' ? (byte)255 : (byte)0;
            int i = (y * w + x) * 4;
            bgra[i] = bgra[i + 1] = bgra[i + 2] = v;
            bgra[i + 3] = 255;
        }
        return new CursorShape(w, h, 0, 0, bgra, new bool[w * h]);
    }
}
