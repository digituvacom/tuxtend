using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Tuxtend;

/// <summary>
/// Gelen kareyi doğrudan Skia ile çizer. WriteableBitmap'in kilitlenip kopyalanması UI iş parçacığını
/// kare başına 30-40 ms bekletiyordu; burada UI tarafında yalnızca tek bir bellek kopyası yapılır,
/// ölçekleyerek çizme işini işleme (render) iş parçacığı üstlenir.
/// </summary>
public sealed class FrameView : Control
{
    private SharedImage? _image;

    /// <summary>BGRA piksellerin kopyasını alır ve yeniden çizim ister.</summary>
    public unsafe void SetFrame(byte[] pixels, int width, int height)
    {
        SKImage? img;
        fixed (byte* p = pixels)
            img = SKImage.FromPixelCopy(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque),
                (nint)p, width * 4);
        if (img is null) return;
        var old = _image;
        _image = new SharedImage(img);
        old?.Release();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var img = _image;
        if (img is null) return;
        var b = new Rect(Bounds.Size);
        context.Custom(new DrawOp(b, img.AddRef()));
    }

    /// <summary>Aynı görüntüyü kullanan çizim işlemleri bitene kadar yerel belleği tutar.</summary>
    private sealed class SharedImage(SKImage image)
    {
        private int _refs = 1;
        public SKImage Image { get; } = image;

        public SharedImage AddRef()
        {
            Interlocked.Increment(ref _refs);
            return this;
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _refs) == 0) Image.Dispose();
        }
    }

    private sealed class DrawOp(Rect bounds, SharedImage img) : ICustomDrawOperation
    {
        private int _disposed;
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (lease is null) return;
            using var api = lease.Lease();
            var canvas = api.SkCanvas;
            var image = img.Image;

            // Oranı koruyarak ortala (Stretch=Uniform gibi)
            double s = Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
            float w = (float)(image.Width * s), h = (float)(image.Height * s);
            float x = (float)(bounds.X + (bounds.Width - w) / 2), y = (float)(bounds.Y + (bounds.Height - h) / 2);
            // Birebir boyutta süzgeç gereksiz; ölçeklenirken doğrusal süzgeç hızlı ve yeterli
            var sampling = Math.Abs(s - 1) < 0.001
                ? new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None)
                : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
            canvas.DrawImage(image, new SKRect(x, y, x + w, y + h), sampling);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) img.Release();
        }
    }
}
