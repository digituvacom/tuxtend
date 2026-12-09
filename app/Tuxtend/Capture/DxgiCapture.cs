using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Tuxtend.Capture;

public enum CaptureResult { NewFrame, PointerOnly, Timeout, Lost }

/// <summary>
/// DXGI Desktop Duplication ile tek bir monitörü yakalar. Kare BGRA olarak <see cref="Frame"/>'e
/// kopyalanır. İmleç yakalanan görüntüde olmadığı için şekli ve konumu ayrıca tutulur.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class DxgiCapture : IDisposable
{
    private readonly MonitorInfo _mon;
    private IDXGIAdapter1? _adapter;
    private IDXGIOutput1? _output;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _ctx;
    private IDXGIOutputDuplication? _dup;
    private ID3D11Texture2D? _staging;

    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>Son temiz kare, BGRA, satır = Width*4.</summary>
    public byte[] Frame { get; private set; } = [];
    public bool HasFrame { get; private set; }

    // İmleç
    public bool PointerVisible { get; private set; }
    public int PointerX { get; private set; }
    public int PointerY { get; private set; }
    public CursorShape? Pointer { get; private set; }

    public DxgiCapture(MonitorInfo mon)
    {
        _mon = mon;
        Init();
    }

    private void Init()
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        factory.EnumAdapters1(_mon.Adapter, out _adapter).CheckError();
        _adapter!.EnumOutputs(_mon.Output, out IDXGIOutput? output).CheckError();
        using (output) _output = output!.QueryInterface<IDXGIOutput1>();

        D3D11.D3D11CreateDevice(_adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1],
            out _device, out _ctx).CheckError();
        CreateDuplication();
    }

    private void CreateDuplication()
    {
        _dup?.Dispose();
        _dup = _output!.DuplicateOutput(_device!);
        var md = _dup.Description.ModeDescription;
        if (Width != (int)md.Width || Height != (int)md.Height)
        {
            Width = (int)md.Width;
            Height = (int)md.Height;
            Frame = new byte[Width * Height * 4];
            HasFrame = false;
            _staging?.Dispose();
            _staging = null;
        }
    }

    /// <summary>Yeni kare veya imleç hareketi gelene kadar en fazla timeoutMs bekler.</summary>
    public CaptureResult Acquire(int timeoutMs)
    {
        if (_dup is null)
        {
            try { CreateDuplication(); }
            catch { Thread.Sleep(Math.Max(timeoutMs, 50)); return CaptureResult.Lost; }
        }

        var hr = _dup!.AcquireNextFrame((uint)Math.Max(0, timeoutMs), out OutduplFrameInfo info, out IDXGIResource? res);
        if (hr == Vortice.DXGI.ResultCode.WaitTimeout)
        {
            // Hareketsiz (özellikle sanal) monitörde DXGI ekran değişene kadar hiç kare vermeyebilir;
            // alıcı boş kalmasın diye ilk kareyi GDI ile al
            if (!HasFrame)
            {
                _noFrameSince ??= Environment.TickCount64;
                if (Environment.TickCount64 - _noFrameSince >= 300 && GrabWithGdi()) return CaptureResult.NewFrame;
            }
            return CaptureResult.Timeout;
        }
        if (hr.Failure)
        {
            // Çözünürlük değişti, UAC/kilit ekranı vb. -> yeniden kur
            _dup.Dispose();
            _dup = null;
            return CaptureResult.Lost;
        }

        bool newImage = info.LastPresentTime != 0 || !HasFrame;
        bool full = !HasFrame || _fullNext;
        _dirty.Clear();
        try
        {
            if (newImage && !full) full = !ReadDirtyRects(info.TotalMetadataBufferSize);
            if (info.LastMouseUpdateTime != 0)
            {
                PointerVisible = info.PointerPosition.Visible;
                PointerX = info.PointerPosition.Position.X;
                PointerY = info.PointerPosition.Position.Y;
            }
            if (info.PointerShapeBufferSize > 0) ReadPointerShape(info.PointerShapeBufferSize);

            if (newImage)
            {
                using var tex = res!.QueryInterface<ID3D11Texture2D>();
                if (_staging is null)
                {
                    var d = tex.Description;
                    _staging = _device!.CreateTexture2D(new Texture2DDescription
                    {
                        Width = d.Width, Height = d.Height, MipLevels = 1, ArraySize = 1,
                        Format = d.Format, SampleDescription = new SampleDescription(1, 0),
                        Usage = ResourceUsage.Staging, CPUAccessFlags = CpuAccessFlags.Read,
                        BindFlags = BindFlags.None, MiscFlags = ResourceOptionFlags.None,
                    });
                }
                _ctx!.CopyResource(_staging, tex);
            }
        }
        finally
        {
            res?.Dispose();
            _dup.ReleaseFrame();
        }

        if (!newImage) return CaptureResult.PointerOnly;

        var map = _ctx!.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            int row = Width * 4;
            fixed (byte* dst = Frame)
            {
                byte* src = (byte*)map.DataPointer;
                if (full)
                {
                    if (map.RowPitch == row)
                        Buffer.MemoryCopy(src, dst, Frame.Length, (long)row * Height);
                    else
                        for (int y = 0; y < Height; y++)
                            Buffer.MemoryCopy(src + (long)y * map.RowPitch, dst + (long)y * row, row, row);
                }
                else
                {
                    // Yalnızca değişen bölgeleri GPU belleğinden oku (ekran kartı belleği okumak yavaş)
                    foreach (var r in _dirty)
                    {
                        int l = Math.Clamp(r.Left, 0, Width), rt = Math.Clamp(r.Right, 0, Width);
                        int t = Math.Clamp(r.Top, 0, Height), b = Math.Clamp(r.Bottom, 0, Height);
                        int bytes = (rt - l) * 4;
                        if (bytes <= 0) continue;
                        for (int y = t; y < b; y++)
                            Buffer.MemoryCopy(src + (long)y * map.RowPitch + l * 4, dst + (long)y * row + l * 4, bytes, bytes);
                    }
                }
            }
        }
        finally { _ctx.Unmap(_staging!, 0); }
        HasFrame = true;
        _fullNext = false;
        _noFrameSince = null;
        return CaptureResult.NewFrame;
    }

    private long? _noFrameSince;
    private bool _fullNext;

    /// <summary>Monitörün şu anki görüntüsünü GDI (BitBlt) ile Frame'e kopyalar. İmleç dahil değil.</summary>
    private bool GrabWithGdi()
    {
        int w = Width, h = Height;
        if (w <= 0 || h <= 0) return false;
        nint screen = GetDC(0);
        if (screen == 0) return false;
        nint mem = 0, bmp = 0, old = 0;
        try
        {
            mem = CreateCompatibleDC(screen);
            var bi = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = w, biHeight = -h, // üstten aşağı
                biPlanes = 1, biBitCount = 32,
            };
            bmp = CreateDIBSection(screen, ref bi, 0, out nint bits, 0, 0);
            if (mem == 0 || bmp == 0 || bits == 0) return false;
            old = SelectObject(mem, bmp);
            if (!BitBlt(mem, 0, 0, w, h, screen, _mon.Left, _mon.Top, 0x00CC0020 /* SRCCOPY */)) return false;
            GdiFlush();
            fixed (byte* dst = Frame)
                Buffer.MemoryCopy((void*)bits, dst, Frame.Length, (long)w * h * 4);
            HasFrame = true;
            Log.Write($"capture: ilk kare GDI ile alındı ({w}x{h}, DXGI kare vermedi)");
            _fullNext = true;   // sonraki DXGI karesi kirli bölgelere değil, tamamına baksın
            _noFrameSince = null;
            return true;
        }
        catch { return false; }
        finally
        {
            if (old != 0) SelectObject(mem, old);
            if (bmp != 0) DeleteObject(bmp);
            if (mem != 0) DeleteDC(mem);
            ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
        public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
        public uint biClrUsed; public uint biClrImportant;
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint hdc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint hdc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint hdc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint hdc, ref BITMAPINFOHEADER bmi, uint usage, out nint bits, nint section, uint offset);

    private readonly List<Vortice.RawRect> _dirty = [];
    private OutduplMoveRect[] _moves = new OutduplMoveRect[64];
    private Vortice.RawRect[] _rects = new Vortice.RawRect[256];

    /// <summary>Taşınan ve değişen bölgeleri okur. false = bilgi yok, tüm kareyi kopyala.</summary>
    private bool ReadDirtyRects(uint metaSize)
    {
        if (metaSize == 0) return false;
        int maxMoves = (int)metaSize / sizeof(OutduplMoveRect) + 1;
        int maxRects = (int)metaSize / sizeof(Vortice.RawRect) + 1;
        if (_moves.Length < maxMoves) _moves = new OutduplMoveRect[maxMoves];
        if (_rects.Length < maxRects) _rects = new Vortice.RawRect[maxRects];

        if (_dup!.GetFrameMoveRects((uint)(_moves.Length * sizeof(OutduplMoveRect)), _moves, out uint moveBytes).Failure)
            return false;
        for (int i = 0; i < moveBytes / sizeof(OutduplMoveRect); i++) _dirty.Add(_moves[i].DestinationRect);

        if (_dup.GetFrameDirtyRects((uint)(_rects.Length * sizeof(Vortice.RawRect)), _rects, out uint dirtyBytes).Failure)
            return false;
        for (int i = 0; i < dirtyBytes / sizeof(Vortice.RawRect); i++) _dirty.Add(_rects[i]);
        return true;
    }

    private void ReadPointerShape(uint size)
    {
        var buf = new byte[size];
        fixed (byte* p = buf)
        {
            var hr = _dup!.GetFramePointerShape(size, (nint)p, out _, out OutduplPointerShapeInfo si);
            if (hr.Failure) return;
            Pointer = CursorShape.FromDxgi(buf, (int)si.Type, (int)si.Width, (int)si.Height, (int)si.Pitch,
                si.HotSpot.X, si.HotSpot.Y);
        }
    }

    public void Dispose()
    {
        _staging?.Dispose();
        _dup?.Dispose();
        _ctx?.Dispose();
        _device?.Dispose();
        _output?.Dispose();
        _adapter?.Dispose();
    }
}
