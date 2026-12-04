using System.Collections;
using ChartEval.Engine;
using ScottPlot;
using ScottPlot.DataSources;
using ScottPlot.Plottables;
using SkiaSharp;
using Drawing = ChartEval.Engine.Drawing;

namespace ChartEval.Charts.Charts;

/// <summary>Zero-copy IReadOnlyList view over an engine buffer (count tracks the live buffer).</summary>
public sealed class BufferList(NumBuffer<double> buf) : IReadOnlyList<double>
{
    public double this[int index] => buf.RawArray[index];
    public int Count => buf.Count;
    public IEnumerator<double> GetEnumerator() { for (int i = 0; i < buf.Count; i++) yield return buf.RawArray[i]; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Custom IPlottable: candles read straight from engine arrays; only the visible index range is iterated.
/// (ScottPlot's built-in CandlestickPlot needs IReadOnlyList&lt;OHLC&gt; and loops over every candle each frame.)</summary>
public sealed class EngineCandles(OhlcvSeries bars) : IPlottable
{
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => [];
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;

    static readonly SKColor Up = new(0x08, 0x99, 0x81), Down = new(0xf2, 0x36, 0x45);

    public void Render(RenderPack rp)
    {
        int n = bars.Count; if (n == 0) return;
        int i0 = Math.Max(0, (int)Math.Floor(Axes.XAxis.Min)), i1 = Math.Min(n - 1, (int)Math.Ceiling(Axes.XAxis.Max));
        float barW = Math.Abs(Axes.GetPixelX(1) - Axes.GetPixelX(0));
        float half = Math.Max(0.5f, barW * 0.35f);
        using var up = new SKPaint { Color = Up, IsAntialias = false, StrokeWidth = 1 };
        using var dn = new SKPaint { Color = Down, IsAntialias = false, StrokeWidth = 1 };
        var O = bars.Open.RawArray; var H = bars.High.RawArray; var L = bars.Low.RawArray; var Cl = bars.Close.RawArray;
        var c = rp.Canvas;
        for (int i = i0; i <= i1; i++)
        {
            var p = Cl[i] >= O[i] ? up : dn;
            float x = Axes.GetPixelX(i);
            c.DrawLine(x, Axes.GetPixelY(H[i]), x, Axes.GetPixelY(L[i]), p);
            if (barW >= 2)
            {
                float yo = Axes.GetPixelY(O[i]), yc = Axes.GetPixelY(Cl[i]);
                c.DrawRect(new SKRect(x - half, Math.Min(yo, yc), x + half, Math.Max(Math.Max(yo, yc), Math.Min(yo, yc) + 1)), p);
            }
        }
    }
}

public sealed class EngineVolume(OhlcvSeries bars) : IPlottable
{
    public bool IsVisible { get; set; } = true;
    public IAxes Axes { get; set; } = new Axes();
    public IEnumerable<LegendItem> LegendItems => [];
    public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;

    public void Render(RenderPack rp)
    {
        int n = bars.Count; if (n == 0) return;
        int i0 = Math.Max(0, (int)Math.Floor(Axes.XAxis.Min)), i1 = Math.Min(n - 1, (int)Math.Ceiling(Axes.XAxis.Max));
        float barW = Math.Abs(Axes.GetPixelX(1) - Axes.GetPixelX(0));
        float half = Math.Max(0.5f, barW * 0.4f);
        using var up = new SKPaint { Color = new SKColor(0x08, 0x99, 0x81, 0x70), IsAntialias = false };
        using var dn = new SKPaint { Color = new SKColor(0xf2, 0x36, 0x45, 0x70), IsAntialias = false };
        var O = bars.Open.RawArray; var Cl = bars.Close.RawArray; var V = bars.Volume.RawArray;
        float y0 = Axes.GetPixelY(0);
        for (int i = i0; i <= i1; i++)
        {
            float x = Axes.GetPixelX(i);
            rp.Canvas.DrawRect(new SKRect(x - half, Axes.GetPixelY(V[i]), x + half, y0), Cl[i] >= O[i] ? up : dn);
        }
    }
}

/// <summary>Renders the representative 2-pane financial chart to an encoded image entirely in .NET.</summary>
public sealed class ScottPlotRenderer
{
    public Plot Price { get; } = new();
    public Plot Rsi { get; } = new();
    readonly ChartModel m;
    readonly List<(Indicator ind, Signal sig)> signals = new();
    readonly Dictionary<int, IPlottable> drawings = new();
    readonly Crosshair cross;
    readonly VerticalLine rsiCross;
    public int Width { get; set; } = 1200;
    public int Height { get; set; } = 700;
    public float Dpr { get; set; } = 1;
    public double From { get; private set; }
    public double To { get; private set; }
    public SKEncodedImageFormat Format { get; set; } = SKEncodedImageFormat.Png;
    public int Quality { get; set; } = 90;
    /// <summary>Lossless PNG with zlib level 1 + Sub filter (fast); default Skia PNG encoding uses level 6 + all filters.</summary>
    public bool FastPng { get; set; } = true;
    public string Mime => Format switch { SKEncodedImageFormat.Jpeg => "image/jpeg", SKEncodedImageFormat.Webp => "image/webp", _ => "image/png" };

    public ScottPlotRenderer(ChartModel model, bool useBuiltInCandles = false)
    {
        m = model;
        var pad = new PixelPadding(70, 60, 4, 8);
        Price.Layout.Fixed(pad);
        Price.RenderManager.ClearCanvasBeforeEachRender = false; // two plots share one canvas (as ScottPlot's Multiplot does)
        Rsi.RenderManager.ClearCanvasBeforeEachRender = false;
        Rsi.Layout.Fixed(new PixelPadding(70, 60, 28, 4));

        if (useBuiltInCandles) Price.Add.Plottable(new CandlestickPlot(new OhlcCopySource(model.Bars)) { Sequential = true });
        else Price.Add.Plottable(new EngineCandles(model.Bars));
        var vol = new EngineVolume(model.Bars);
        vol.Axes.YAxis = Price.Axes.Right;
        Price.Add.Plottable(vol);

        foreach (var ind in model.Indicators)
        {
            var plot = ind.Pane == 0 ? Price : Rsi;
            var sig = plot.Add.Signal(new SignalSourceDouble(new BufferList(ind.Values), 1));
            sig.Color = Color.FromHex(ind.Color);
            sig.LineWidth = ind.Pane == 0 ? 1.5f : 2f;
            sig.MaximumMarkerSize = 0;
            sig.MinRenderIndex = ind.WarmUp;
            signals.Add((ind, sig));
        }
        Rsi.Add.HorizontalLine(70, 1, Colors.Gray, LinePattern.Dashed);
        Rsi.Add.HorizontalLine(30, 1, Colors.Gray, LinePattern.Dashed);

        cross = Price.Add.Crosshair(0, 0); cross.IsVisible = false; cross.LineColor = Colors.Gray;
        rsiCross = Rsi.Add.VerticalLine(0, 1, Colors.Gray); rsiCross.IsVisible = false;

        Price.Axes.Bottom.TickLabelStyle.IsVisible = false;
        Rsi.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = FormatIndex };
        foreach (var d in model.Drawings.Items) ApplyDrawing(d);
    }

    string FormatIndex(double x)
    {
        int i = (int)Math.Round(x);
        return i >= 0 && i < m.Bars.Count ? DateTimeOffset.FromUnixTimeSeconds(m.Bars.Time[i]).ToString("MM-dd HH:mm") : "";
    }

    public void SetView(double from, double to) { From = from; To = to; }

    public void SetCrosshair(double fx, double fy)
    {
        if (fx < 0) { cross.IsVisible = rsiCross.IsVisible = false; return; }
        ApplyLimits();
        var lim = Price.Axes.GetLimits();
        double x = Math.Round(From + fx * (To - From));
        cross.Position = new Coordinates(x, lim.Top - fy * (lim.Top - lim.Bottom));
        rsiCross.X = x;
        cross.IsVisible = rsiCross.IsVisible = true;
    }

    public void ApplyDrawings(IEnumerable<DrawingChange> changes)
    {
        foreach (var c in changes)
        {
            if (drawings.Remove(c.Id, out var old)) { Price.Remove(old); Rsi.Remove(old); }
            if (!c.Removed) ApplyDrawing(c.Item!);
        }
    }

    void ApplyDrawing(Drawing d)
    {
        var plot = d.Pane == 0 ? Price : Rsi;
        double x1 = m.Bars.IndexOf(d.T1), x2 = m.Bars.IndexOf(d.T2);
        IPlottable p;
        if (d.Kind == DrawingKind.Line)
        {
            var lp = plot.Add.Line(x1, d.V1, x2, d.V2);
            lp.LineWidth = 2; lp.LineColor = Color.FromHex(d.Color); lp.MarkerSize = 0;
            p = lp;
        }
        else
        {
            var t = plot.Add.Text(d.Text, x2, d.V2);
            t.FontColor = Color.FromHex(d.Color); t.FontSize = 12; t.OffsetY = 4;
            p = t;
        }
        drawings[d.Id] = p;
    }

    void ApplyLimits()
    {
        var b = m.Bars;
        foreach (var (ind, sig) in signals) sig.MinRenderIndex = ind.WarmUp;
        int i0 = Math.Max(0, (int)Math.Floor(From)), i1 = Math.Min(b.Count - 1, (int)Math.Ceiling(To));
        double lo = double.MaxValue, hi = double.MinValue, vmax = 0;
        var H = b.High.RawArray; var L = b.Low.RawArray; var V = b.Volume.RawArray;
        for (int i = i0; i <= i1; i++) { if (L[i] < lo) lo = L[i]; if (H[i] > hi) hi = H[i]; if (V[i] > vmax) vmax = V[i]; }
        double pad = (hi - lo) * 0.05;
        Price.Axes.SetLimits(From - 0.5, To + 0.5, lo - pad, hi + pad);
        Price.Axes.Right.Range.Set(0, vmax * 5);
        Rsi.Axes.SetLimits(From - 0.5, To + 0.5, 0, 100);
    }

    public byte[] Render()
    {
        ApplyLimits();
        int pw = (int)Math.Round(Width * Dpr), ph = (int)Math.Round(Height * Dpr);
        using var surface = SKSurface.Create(new SKImageInfo(pw, ph, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        c.Clear(SKColors.White);
        c.Scale(Dpr);
        int top = (int)(Height * 0.72);
        Price.Render(c, new PixelRect(0, Width, top, 0));
        Rsi.Render(c, new PixelRect(0, Width, Height, top));
        using var img = surface.Snapshot();
        if (Format == SKEncodedImageFormat.Png && FastPng)
        {
            using var pm = img.PeekPixels();
            using var fast = pm.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, 1));
            return fast.ToArray();
        }
        using var data = img.Encode(Format, Quality);
        return data.ToArray();
    }
}

/// <summary>What ScottPlot's built-in CandlestickPlot needs: a materialised IReadOnlyList&lt;OHLC&gt; (copy, 48 B/candle).
/// Used only by the micro-benchmark to quantify the built-in path.</summary>
public sealed class OhlcCopySource : IOHLCSource
{
    readonly List<OHLC> list;
    public OhlcCopySource(OhlcvSeries b)
    {
        list = new List<OHLC>(b.Count);
        for (int i = 0; i < b.Count; i++)
            list.Add(new OHLC(b.Open[i], b.High[i], b.Low[i], b.Close[i], DateTimeOffset.FromUnixTimeSeconds(b.Time[i]).UtcDateTime, TimeSpan.FromMinutes(5)));
    }
    public int Count => list.Count;
    public IReadOnlyList<OHLC> GetOHLCs() => list;
    public CoordinateRange GetLimitsX() => new(0, list.Count);
    public CoordinateRange GetLimitsY() => GetPriceRange(0, list.Count - 1);
    public AxisLimits GetLimits() => new(GetLimitsX(), GetLimitsY());
    public CoordinateRange GetPriceRange(int i1, int i2)
    {
        double lo = double.MaxValue, hi = double.MinValue;
        for (int i = Math.Max(0, i1); i <= Math.Min(list.Count - 1, i2); i++) { lo = Math.Min(lo, list[i].Low); hi = Math.Max(hi, list[i].High); }
        return new(lo, hi);
    }
}
