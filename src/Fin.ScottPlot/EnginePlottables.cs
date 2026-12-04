using ChartEval.Engine;
using ScottPlot;
using SkiaSharp;
namespace Fin.Sp;

/// <summary>Candles read directly from engine arrays (zero-copy); only the visible index range is drawn.
/// ScottPlot's built-in CandlestickPlot needs IReadOnlyList&lt;OHLC&gt; and walks every candle per frame (1.4 s at 1M).</summary>
public sealed class EngineCandles(Func<OhlcvSeries?> bars) : IPlottable
{
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => [];
    public AxisLimits GetAxisLimits() { var b = bars(); return b is null || b.Count == 0 ? AxisLimits.NoLimits : new(-1, b.Count, b.Low[b.Count - 1], b.High[b.Count - 1]); }
    public SKColor Up { get; set; } = new(0x08, 0x99, 0x81);
    public SKColor Down { get; set; } = new(0xf2, 0x36, 0x45);

    public void Render(RenderPack rp)
    {
        var b = bars(); if (b is null) return; int n = b.Count; if (n == 0) return;
        int i0 = Math.Max(0, (int)Math.Floor(Axes.XAxis.Min)), i1 = Math.Min(n - 1, (int)Math.Ceiling(Axes.XAxis.Max));
        float barW = Math.Abs(Axes.GetPixelX(1) - Axes.GetPixelX(0)), half = Math.Max(0.5f, barW * 0.35f);
        using var up = new SKPaint { Color = Up, IsAntialias = false, StrokeWidth = 1 };
        using var dn = new SKPaint { Color = Down, IsAntialias = false, StrokeWidth = 1 };
        var O = b.Open.RawArray; var H = b.High.RawArray; var L = b.Low.RawArray; var C = b.Close.RawArray;
        for (int i = i0; i <= i1; i++)
        {
            var p = C[i] >= O[i] ? up : dn; float x = Axes.GetPixelX(i);
            rp.Canvas.DrawLine(x, Axes.GetPixelY(H[i]), x, Axes.GetPixelY(L[i]), p);
            if (barW >= 2)
            {
                float yo = Axes.GetPixelY(O[i]), yc = Axes.GetPixelY(C[i]);
                rp.Canvas.DrawRect(new SKRect(x - half, Math.Min(yo, yc), x + half, Math.Max(Math.Max(yo, yc), Math.Min(yo, yc) + 1)), p);
            }
        }
    }
}

public sealed class EngineVolume(Func<OhlcvSeries?> bars) : IPlottable
{
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => [];
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;
    public void Render(RenderPack rp)
    {
        var b = bars(); if (b is null) return; int n = b.Count; if (n == 0) return;
        int i0 = Math.Max(0, (int)Math.Floor(Axes.XAxis.Min)), i1 = Math.Min(n - 1, (int)Math.Ceiling(Axes.XAxis.Max));
        float barW = Math.Abs(Axes.GetPixelX(1) - Axes.GetPixelX(0)), half = Math.Max(0.5f, barW * 0.4f);
        using var up = new SKPaint { Color = new SKColor(0x08, 0x99, 0x81, 0x60), IsAntialias = false };
        using var dn = new SKPaint { Color = new SKColor(0xf2, 0x36, 0x45, 0x60), IsAntialias = false };
        var O = b.Open.RawArray; var C = b.Close.RawArray; var V = b.Volume.RawArray; float y0 = Axes.GetPixelY(0);
        for (int i = i0; i <= i1; i++) { float x = Axes.GetPixelX(i); rp.Canvas.DrawRect(new SKRect(x - half, Axes.GetPixelY(V[i]), x + half, y0), C[i] >= O[i] ? up : dn); }
    }
}

/// <summary>Zero-copy, live-count view over an engine buffer for ScottPlot Signal plots.</summary>
public sealed class BufferList(NumBuffer<double> buf) : IReadOnlyList<double>
{
    public double this[int index] => buf.RawArray[index];
    public int Count => buf.Count;
    public IEnumerator<double> GetEnumerator() { for (int i = 0; i < buf.Count; i++) yield return buf.RawArray[i]; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
