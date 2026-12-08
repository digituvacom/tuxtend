using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Tuxtend.Net;

namespace Tuxtend;

/// <summary>Windows'tan gelen görüntüyü (tam ekran) gösteren pencere.</summary>
public partial class ViewerWindow : Window
{
    private readonly ReceiverService _rx;
    private WriteableBitmap? _wb;
    private DecodedFrame? _held;
    private int _posted;
    private int _shown;
    private DateTime _lastFrame = DateTime.MinValue;
    private string _status = "";
    private PixelSize _screen;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    // Tasarımcı için
    public ViewerWindow() : this("127.0.0.1", Protocol.DefaultPort, false, null) { }

    public ViewerWindow(string host, int port, bool fullscreen, Window? screenOf)
    {
        InitializeComponent();
        Title = L.ViewerTitle;
        KeysText.Text = L.ViewerKeys;

        // Ana pencerenin bulunduğu ekranda aç
        var scr = screenOf?.Screens.ScreenFromWindow(screenOf) ?? Screens.Primary;
        if (scr != null)
        {
            _screen = scr.Bounds.Size;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = scr.WorkingArea.Position + new PixelPoint(40, 40);
        }

        _rx = new ReceiverService(host, port, () => (_screen.Width, _screen.Height));
        _rx.Status += s => Log.Write("recv: " + s);
        _rx.NetFps += f => Log.Write($"recv net fps: {f:0.0}  shown: {Interlocked.Exchange(ref _shown, 0)}  frame: {_wb?.PixelSize}");
        _rx.Status += s => Dispatcher.UIThread.Post(() => { _status = s; StatusText.Text = s; });
        _rx.FrameReady += () =>
        {
            if (Interlocked.Exchange(ref _posted, 1) == 0)
                Dispatcher.UIThread.Post(Present, DispatcherPriority.Render);
        };

        _timer.Tick += (_, _) =>
        {
            SaveSnapshotIfAsked();
            bool stale = DateTime.UtcNow - _lastFrame > TimeSpan.FromSeconds(3);
            if (stale && !StatusPanel.IsVisible)
            {
                StatusText.Text = _status;
                StatusPanel.IsVisible = true;
            }
        };

        Opened += (_, _) =>
        {
            if (fullscreen) SetFullscreen(true);
            var s = Screens.ScreenFromWindow(this);
            if (s != null) _screen = s.Bounds.Size;
            _rx.Start();
            _timer.Start();
        };
        Closing += (_, _) =>
        {
            _timer.Stop();
            _rx.Dispose();
        };
        KeyDown += OnKey;
    }

    private DateTime _opened = DateTime.UtcNow;
    private bool _snapSaved;

    /// <summary>Tanı: --snapshot dosya.png ile açılıştan 6 sn sonra gelen görüntüyü kaydeder.</summary>
    private unsafe void SaveSnapshotIfAsked()
    {
        var path = Program.Arg("--snapshot");
        if (path is null || _snapSaved || _held is null || DateTime.UtcNow - _opened < TimeSpan.FromSeconds(6)) return;
        _snapSaved = true;
        var f = _held;
        fixed (byte* p = f.Pixels)
        {
            using var bmp = new SkiaSharp.SKBitmap();
            bmp.InstallPixels(new SkiaSharp.SKImageInfo(f.Width, f.Height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Opaque), (nint)p, f.Width * 4);
            using var data = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(path, data.ToArray());
        }
        Log.Write("snapshot saved: " + path);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
            case Key.Q:
                Close();
                break;
            case Key.F:
            case Key.F11:
                SetFullscreen(WindowState != WindowState.FullScreen);
                break;
        }
    }

    private void SetFullscreen(bool on)
    {
        WindowState = on ? WindowState.FullScreen : WindowState.Normal;
        // İmleci Windows tarafı çiziyor; tam ekranda kendi imlecimizi gizle
        Cursor = on ? new Cursor(StandardCursorType.None) : Cursor.Default;
    }

    private unsafe void Present()
    {
        Interlocked.Exchange(ref _posted, 0);
        var f = _rx.TakeFrame(_held);
        if (f is null) return;
        _held = f;

        if (_wb is null || _wb.PixelSize.Width != f.Width || _wb.PixelSize.Height != f.Height)
        {
            _wb?.Dispose();
            _wb = new WriteableBitmap(new PixelSize(f.Width, f.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Opaque);
            View.Source = _wb;
        }

        using (var fb = _wb.Lock())
        {
            int row = f.Width * 4;
            fixed (byte* src = f.Pixels)
            {
                byte* dst = (byte*)fb.Address;
                if (fb.RowBytes == row)
                    Buffer.MemoryCopy(src, dst, (long)row * f.Height, (long)row * f.Height);
                else
                    for (int y = 0; y < f.Height; y++)
                        Buffer.MemoryCopy(src + (long)y * row, dst + (long)y * fb.RowBytes, row, row);
            }
        }
        View.InvalidateVisual();
        _lastFrame = DateTime.UtcNow;
        Interlocked.Increment(ref _shown);
        if (StatusPanel.IsVisible) StatusPanel.IsVisible = false;
    }
}
