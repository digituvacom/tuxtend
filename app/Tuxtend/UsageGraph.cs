using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Tuxtend;

/// <summary>Son 60 saniyenin ağ kullanımını (Mbit/s) çubuk grafik olarak çizer.</summary>
public sealed class UsageGraph : Control
{
    public const int Capacity = 60;
    private readonly double[] _values = new double[Capacity];
    private int _count, _head;

    private static readonly IBrush Bar = new SolidColorBrush(Color.Parse("#FFB000"));
    private static readonly IBrush BarDim = new SolidColorBrush(Color.Parse("#5A4512"));
    private static readonly IPen Grid = new Pen(new SolidColorBrush(Color.Parse("#2A313B")), 1);
    private static readonly Typeface Mono = new("Cascadia Mono,Consolas,DejaVu Sans Mono,monospace");
    private static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#9AA3AE"));

    public void Push(double mbps)
    {
        _values[_head] = Math.Max(0, mbps);
        _head = (_head + 1) % Capacity;
        if (_count < Capacity) _count++;
        InvalidateVisual();
    }

    public void Clear()
    {
        _count = 0; _head = 0;
        Array.Clear(_values);
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        var b = Bounds;
        double w = b.Width, h = b.Height;
        if (w <= 0 || h <= 0) return;

        double max = 1;
        for (int i = 0; i < _count; i++) max = Math.Max(max, _values[i]);
        double top = NiceCeiling(max);

        // Yatay kılavuz çizgileri + ölçek
        for (int g = 0; g <= 2; g++)
        {
            double y = Math.Round(h * g / 2) + 0.5;
            ctx.DrawLine(Grid, new Point(0, y), new Point(w, y));
        }
        var label = new FormattedText($"{top:0.#} Mbit/s", System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, Mono, 11, Muted);
        ctx.DrawText(label, new Point(4, 2));

        // Çubuklar: en yeni sağda
        double slot = w / Capacity;
        double bw = Math.Max(1, slot - 2);
        for (int i = 0; i < _count; i++)
        {
            int idx = (_head - 1 - i + Capacity) % Capacity;
            double v = _values[idx];
            double bh = v <= 0 ? 0 : Math.Max(2, v / top * (h - 2));
            double x = w - (i + 1) * slot + 1;
            if (bh > 0) ctx.FillRectangle(i == 0 ? Bar : BarDim, new Rect(x, h - bh, bw, bh));
        }
    }

    private static double NiceCeiling(double v)
    {
        double[] steps = { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000 };
        foreach (var s in steps) if (v <= s) return s;
        return Math.Ceiling(v / 1000) * 1000;
    }
}
