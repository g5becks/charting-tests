using System.Collections.ObjectModel;
using ChartEval.Engine;
using Fin.Core;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
namespace Fin.Lc;

/// <summary>
/// Platform-neutral TradingView-style chart definition in LiveCharts2's own MVVM model. The SAME instance is bound by
/// LiveChartsCore.SkiaSharpView.Maui.CartesianChart (Mac Catalyst) and LiveChartsCore.SkiaSharpView.Blazor.CartesianChart
/// (WebAssembly): two views (price pane, RSI pane) joined with SharedAxes.
/// </summary>
public sealed class LcFinancialChart
{
    public ObservableCollection<ISeries> PriceSeries { get; } = new();
    public ObservableCollection<ISeries> RsiSeries { get; } = new();
    public Axis[] PriceX { get; } = [new Axis()];
    public Axis[] PriceY { get; } = [new Axis { Position = AxisPosition.End }, new Axis { IsVisible = false, ShowSeparatorLines = false }];
    public Axis[] RsiX { get; } = [new Axis()];
    public Axis[] RsiY { get; } = [new Axis { Position = AxisPosition.End, MinLimit = 0, MaxLimit = 100 }];
    public ObservableCollection<RectangularSection> PriceSections { get; } = new();
    public ObservableCollection<RectangularSection> RsiSections { get; } = new();
    public ChartModel Model { get; private set; } = null!;
    public ChartTheme Theme { get; private set; } = ChartTheme.Light;
    public SKColor Background { get; private set; } = SKColors.White;
    readonly List<FinancialPointI> candles = new();
    readonly List<LineSeries<double>> lines = new();
    readonly Dictionary<int, (ISeries series, int pane)> drawings = new();
    readonly List<ICartesianChartView> views = new();

    /// <summary>Raised when a bound view must redraw (data mutated in place without collection notifications).</summary>
    public event Action? Invalidated;
    public event Action? ThemeChanged;

    public LcFinancialChart()
    {
        PriceX[0].Labeler = FormatIndex; RsiX[0].Labeler = FormatIndex;
        PriceX[0].LabelsPaint = null; // time labels only on the bottom pane
        SharedAxes.Set(PriceX[0], RsiX[0]);
        foreach (var a in new[] { PriceX[0], RsiX[0], PriceY[0], RsiY[0] }) { a.CrosshairSnapEnabled = false; a.TextSize = 11; }
        RsiSections.Add(new RectangularSection { Yi = 30, Yj = 70, Fill = new SolidColorPaint(new SKColor(126, 87, 194, 24)) });
        PriceX[0].PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(Axis.MinLimit) or nameof(Axis.MaxLimit))) return;
            RsiX[0].MinLimit = PriceX[0].MinLimit; RsiX[0].MaxLimit = PriceX[0].MaxLimit; // explicit; SharedAxes also syncs live views
            FitY();
        };
        ApplyTheme(ChartTheme.Light);
    }

    /// <summary>Called by each platform view after creation (both views implement ICartesianChartView).</summary>
    public void Attach(ICartesianChartView view)
    {
        views.Add(view);
        view.AnimationsSpeed = TimeSpan.Zero;          // trading charts: no tweening
        view.EasingFunction = null;
        view.ZoomMode = ZoomAndPanMode.X;
        view.UpdaterThrottler = TimeSpan.Zero;         // default 50 ms adds latency to every interaction
    }
    public void Detach(ICartesianChartView view) => views.Remove(view);

    string FormatIndex(double x)
    {
        int i = (int)Math.Round(x);
        return Model is not null && i >= 0 && i < Model.Bars.Count ? DateTimeOffset.FromUnixTimeSeconds(Model.Bars.Time[i]).ToString("MM-dd HH:mm") : "";
    }

    public void Load(ChartModel m, int visible)
    {
        Model = m;
        PriceSeries.Clear(); RsiSeries.Clear(); lines.Clear(); drawings.Clear(); candles.Clear();
        var b = m.Bars;
        candles.Capacity = b.Count + 4096;
        for (int i = 0; i < b.Count; i++) candles.Add(new FinancialPointI(b.High[i], b.Open[i], b.Close[i], b.Low[i]));
        PriceSeries.Add(new ColumnSeries<double>
        {
            Values = new BufferList(b.Volume), ScalesYAt = 1, Fill = new SolidColorPaint(new SKColor(120, 144, 156, 90)), Stroke = null,
            Padding = 0, MaxBarWidth = double.MaxValue, IsHoverable = false, Name = "Volume",
        });
        PriceSeries.Add(new CandlesticksSeries<FinancialPointI>
        {
            Values = candles, Name = m.Bars.Count.ToString(),
            UpFill = new SolidColorPaint(new SKColor(0x08, 0x99, 0x81)), UpStroke = new SolidColorPaint(new SKColor(0x08, 0x99, 0x81)) { StrokeThickness = 1 },
            DownFill = new SolidColorPaint(new SKColor(0xf2, 0x36, 0x45)), DownStroke = new SolidColorPaint(new SKColor(0xf2, 0x36, 0x45)) { StrokeThickness = 1 },
            MaxBarWidth = double.MaxValue,
        });
        foreach (var ind in m.Indicators)
        {
            var ls = new LineSeries<double>
            {
                Values = new BufferList(ind.Values), Name = ind.Name, GeometrySize = 0, GeometryFill = null, GeometryStroke = null, Fill = null,
                LineSmoothness = 0, Stroke = new SolidColorPaint(SKColor.Parse(ind.Color)) { StrokeThickness = ind.Pane == 0 ? 1.5f : 2f },
                IsHoverable = ind.Pane == 1,
            };
            lines.Add(ls);
            (ind.Pane == 0 ? PriceSeries : RsiSeries).Add(ls);
        }
        foreach (var d in m.Drawings.Items) AddDrawing(d);
        int n = b.Count;
        SetView(n - visible, n - 1);
    }

    public void SetView(double from, double to) { PriceX[0].MinLimit = from - 0.5; PriceX[0].MaxLimit = to + 0.5; }

    /// <summary>Fit price/volume Y to the visible X range whenever X changes (zoom, pan, programmatic).</summary>
    void FitY()
    {
        if (Model is null) return;
        var b = Model.Bars; int n = b.Count; if (n == 0) return;
        int i0 = Math.Clamp((int)Math.Floor(PriceX[0].MinLimit ?? 0), 0, n - 1), i1 = Math.Clamp((int)Math.Ceiling(PriceX[0].MaxLimit ?? n - 1), 0, n - 1);
        double lo = double.MaxValue, hi = double.MinValue, vmax = 1;
        var H = b.High.RawArray; var L = b.Low.RawArray; var V = b.Volume.RawArray;
        for (int i = i0; i <= i1; i++) { if (L[i] < lo) lo = L[i]; if (H[i] > hi) hi = H[i]; if (V[i] > vmax) vmax = V[i]; }
        double pad = (hi - lo) * 0.06 + 1e-9;
        PriceY[0].MinLimit = lo - pad; PriceY[0].MaxLimit = hi + pad;
        PriceY[1].MinLimit = 0; PriceY[1].MaxLimit = vmax * 5;
    }

    public void UpdatedTail(bool appended)
    {
        var b = Model.Bars; int i = b.Count - 1;
        if (appended) candles.Add(new FinancialPointI(b.High[i], b.Open[i], b.Close[i], b.Low[i]));
        else { var c = candles[i]; c.High = b.High[i]; c.Low = b.Low[i]; c.Close = b.Close[i]; }
        if (appended && (PriceX[0].MaxLimit ?? 0) >= i - 3) SetView((PriceX[0].MinLimit ?? 0) + 1.5, (PriceX[0].MaxLimit ?? 0) + 0.5);
        else FitY();
        Invalidate();
    }

    public void Invalidate() { Invalidated?.Invoke(); foreach (var v in views) v.CoreChart.Update(new() { Throttling = false, IsAutomaticUpdate = false }); }

    public void SetIndicatorVisible(int k, bool visible) => lines[k].IsVisible = visible;

    /// <summary>Apply shared workspace state (theme, indicator visibility). Same code on every platform.</summary>
    public void Apply(WorkspaceState s)
    {
        if (s.Theme != Theme) ApplyTheme(s.Theme);
        for (int k = 0; k < lines.Count; k++) lines[k].IsVisible = !s.HiddenIndicators.Contains(k);
        Invalidate();
    }

    public void ApplyTheme(ChartTheme t)
    {
        Theme = t;
        bool dark = t == ChartTheme.Dark;
        Background = dark ? SKColor.Parse("#131722") : SKColors.White;
        var text = new SolidColorPaint(dark ? SKColor.Parse("#b2b5be") : SKColor.Parse("#333333"));
        var grid = new SolidColorPaint(dark ? SKColor.Parse("#2a2e39") : SKColor.Parse("#e6e6e6")) { StrokeThickness = 1 };
        var cross = new SolidColorPaint(dark ? SKColor.Parse("#9598a1") : SKColors.Gray) { StrokeThickness = 1, PathEffect = new LiveChartsCore.SkiaSharpView.Painting.Effects.DashEffect([4, 4]) };
        foreach (var a in new[] { PriceX[0], RsiX[0], PriceY[0], RsiY[0] })
        {
            a.SeparatorsPaint = grid; a.CrosshairPaint = cross;
            a.CrosshairLabelsBackground = (dark ? SKColor.Parse("#363a45") : SKColor.Parse("#131722")).AsLvcColor();
            a.CrosshairLabelsPaint = new SolidColorPaint(SKColors.White);
        }
        RsiX[0].LabelsPaint = text; PriceY[0].LabelsPaint = text; RsiY[0].LabelsPaint = text;
        ThemeChanged?.Invoke(); // views apply Background (BackColor is settable only on the concrete MAUI/Blazor controls)
    }

    public void ApplyDrawings(IEnumerable<DrawingChange> changes)
    {
        foreach (var c in changes)
        {
            if (drawings.Remove(c.Id, out var old)) (old.pane == 0 ? PriceSeries : RsiSeries).Remove(old.series);
            if (!c.Removed) AddDrawing(c.Item!);
        }
    }

    /// <summary>Data-coordinate drawings in LiveCharts' model: a 2-point LineSeries per trendline; a 1-point scatter
    /// series with a data label per text label. (LiveCharts "Visual" elements are pixel-positioned.)</summary>
    void AddDrawing(Drawing d)
    {
        double x1 = Model.Bars.IndexOf(d.T1), x2 = Model.Bars.IndexOf(d.T2);
        ISeries s = d.Kind == DrawingKind.Line
            ? new LineSeries<ObservablePoint>
            {
                Values = [new(x1, d.V1), new(x2, d.V2)], GeometrySize = 0, GeometryFill = null, GeometryStroke = null, Fill = null, LineSmoothness = 0,
                Stroke = new SolidColorPaint(SKColor.Parse(d.Color)) { StrokeThickness = 2 }, IsHoverable = false,
            }
            : new ScatterSeries<ObservablePoint>
            {
                Values = [new(x2, d.V2)], GeometrySize = 0, Fill = null, Stroke = null, IsHoverable = false,
                DataLabelsPaint = new SolidColorPaint(SKColor.Parse(d.Color)), DataLabelsSize = 12, DataLabelsPosition = DataLabelsPosition.Bottom,
                DataLabelsFormatter = _ => d.Text,
            };
        drawings[d.Id] = (s, d.Pane);
        (d.Pane == 0 ? PriceSeries : RsiSeries).Add(s);
    }
}

/// <summary>Zero-copy, live-count view over an engine buffer (LiveCharts still creates one ChartPoint per value internally).</summary>
public sealed class BufferList(NumBuffer<double> buf) : IReadOnlyList<double>, System.Collections.ICollection
{
    public double this[int index] => buf.RawArray[index];
    public int Count => buf.Count;
    public IEnumerator<double> GetEnumerator() { for (int i = 0; i < buf.Count; i++) yield return buf.RawArray[i]; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    public bool IsSynchronized => false;
    public object SyncRoot => this;
    public void CopyTo(Array array, int index) { for (int i = 0; i < buf.Count; i++) array.SetValue(buf.RawArray[i], index + i); }
}
