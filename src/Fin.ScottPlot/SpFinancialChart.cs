using ChartEval.Engine;
using Fin.Core;
using ScottPlot;
using ScottPlot.DataSources;
using ScottPlot.Interactivity;
using ScottPlot.Plottables;
using Drawing = ChartEval.Engine.Drawing;
namespace Fin.Sp;

/// <summary>
/// Platform-neutral TradingView-style chart built on ScottPlot's Multiplot. Works with ANY IPlotControl
/// (ScottPlot.Maui MauiPlot on Mac Catalyst, ScottPlot.Blazor BlazorPlot/BlazorPlotGL in WebAssembly).
/// Interaction uses ScottPlot's own UserInputProcessor plus one custom IUserActionResponse (crosshair).
/// </summary>
public sealed class SpFinancialChart : IMultiplotPreRenderAction
{
    public Multiplot Multiplot { get; } = new();
    public Plot Price { get; }
    public Plot Rsi { get; }
    public ChartModel Model { get; private set; } = null!;
    public IPlotControl? Control { get; private set; }
    public ChartTheme Theme { get; private set; } = ChartTheme.Light;
    readonly EngineCandles candles; readonly EngineVolume volume;
    readonly List<(Indicator ind, Signal sig)> signals = new();
    readonly Dictionary<int, IPlottable> drawings = new();
    readonly Crosshair cross; readonly VerticalLine rsiCross; readonly HorizontalLine ob, os;
    public event Action<RenderDetails>? Rendered;
    long renderClock;
    /// <summary>Wall time of the last full Multiplot render (both panes), measured inside ScottPlot's render pass.</summary>
    public double LastRenderMs { get; private set; } = double.NaN;

    public SpFinancialChart()
    {
        Price = Multiplot.Subplots.GetPlot(0);
        Rsi = Multiplot.AddPlot();
        // Resizable panes: ScottPlot's DraggableRows layout; dividers are dragged with the mouse (built-in response).
        var layout = new global::ScottPlot.MultiplotLayouts.DraggableRows(); layout.SetHeights([480, 170]); layout.ExpandingPlotIndex = 0;
        Multiplot.Layout = layout;
        Multiplot.SharedAxes.ShareX([Price, Rsi]);
        Multiplot.PreRenderActions.Add(this);
        Price.Layout.Fixed(new PixelPadding(70, 64, 4, 8));
        Rsi.Layout.Fixed(new PixelPadding(70, 64, 26, 4));
        Price.Axes.Bottom.TickLabelStyle.IsVisible = false;
        candles = new EngineCandles(() => Model?.Bars); volume = new EngineVolume(() => Model?.Bars);
        Price.Add.Plottable(volume); volume.Axes.YAxis = Price.Axes.Right;
        Price.Add.Plottable(candles);
        ob = Rsi.Add.HorizontalLine(70, 1, Colors.Gray, LinePattern.Dashed); os = Rsi.Add.HorizontalLine(30, 1, Colors.Gray, LinePattern.Dashed);
        cross = Price.Add.Crosshair(0, 0); cross.IsVisible = false;
        rsiCross = Rsi.Add.VerticalLine(0, 1); rsiCross.IsVisible = false;
        Rsi.Axes.Bottom.TickGenerator = new global::ScottPlot.TickGenerators.NumericAutomatic { LabelFormatter = FormatIndex };
        Rsi.Axes.SetLimitsY(0, 100);
        Rsi.Axes.Rules.Add(new global::ScottPlot.AxisRules.LockedVertical(Rsi.Axes.Left, 0, 100));
        Price.RenderManager.RenderStarting += (_, _) => renderClock = System.Diagnostics.Stopwatch.GetTimestamp();
        Rsi.RenderManager.RenderFinished += (_, d) => { LastRenderMs = System.Diagnostics.Stopwatch.GetElapsedTime(renderClock).TotalMilliseconds; Rendered?.Invoke(d); };  // Rsi renders last
        ApplyTheme(ChartTheme.Light);
    }

    /// <summary>Wire to a platform control. Same call on MAUI and Blazor.</summary>
    public void Attach(IPlotControl control)
    {
        Control = control;
        control.Multiplot = Multiplot;
        control.UserInputProcessor.UserActionResponses.Add(new CrosshairResponse(this));
        control.UserInputProcessor.IsEnabled = true;
    }

    string FormatIndex(double x)
    {
        int i = (int)Math.Round(x);
        return Model is not null && i >= 0 && i < Model.Bars.Count ? DateTimeOffset.FromUnixTimeSeconds(Model.Bars.Time[i]).ToString("MM-dd HH:mm") : "";
    }

    public void Load(ChartModel m, int visible)
    {
        Model = m;
        foreach (var (_, s) in signals) { Price.Remove(s); Rsi.Remove(s); }
        signals.Clear();
        foreach (var p in drawings.Values) { Price.Remove(p); Rsi.Remove(p); }
        drawings.Clear();
        foreach (var ind in m.Indicators)
        {
            var plot = ind.Pane == 0 ? Price : Rsi;
            var s = plot.Add.Signal(new SignalSourceDouble(new BufferList(ind.Values), 1));
            s.Color = Color.FromHex(ind.Color); s.LineWidth = ind.Pane == 0 ? 1.5f : 2f; s.MaximumMarkerSize = 0; s.MinRenderIndex = ind.WarmUp;
            signals.Add((ind, s));
        }
        foreach (var d in m.Drawings.Items) AddDrawing(d);
        int n = m.Bars.Count;
        SetView(n - visible, n - 1);
    }

    public void SetView(double from, double to) => Price.Axes.SetLimitsX(from - 0.5, to + 0.5);
    public void Refresh() => Control?.Refresh();

    /// <summary>Pre-render: fit price/volume Y to the visible X range (TradingView behaviour), RSI X follows via ShareX.</summary>
    public void Invoke()
    {
        if (Model is null) return;
        Multiplot.SharedAxes.UpdateSharedPlotAxisLimits();
        var b = Model.Bars; var x = Price.Axes.Bottom.Range;
        int i0 = Math.Clamp((int)Math.Floor(x.Min), 0, b.Count - 1), i1 = Math.Clamp((int)Math.Ceiling(x.Max), 0, b.Count - 1);
        double lo = double.MaxValue, hi = double.MinValue, vmax = 1;
        var H = b.High.RawArray; var L = b.Low.RawArray; var V = b.Volume.RawArray;
        for (int i = i0; i <= i1; i++) { if (L[i] < lo) lo = L[i]; if (H[i] > hi) hi = H[i]; if (V[i] > vmax) vmax = V[i]; }
        if (lo <= hi) { double pad = (hi - lo) * 0.06 + 1e-9; Price.Axes.SetLimitsY(lo - pad, hi + pad); }
        Price.Axes.Right.Range.Set(0, vmax * 5);
        foreach (var (ind, s) in signals) s.MinRenderIndex = ind.WarmUp;
    }

    public void SetIndicatorVisible(int k, bool visible) { signals[k].sig.IsVisible = visible; }

    /// <summary>Apply shared workspace state (theme, indicator visibility). Same code on every platform.</summary>
    public void Apply(WorkspaceState s)
    {
        if (s.Theme != Theme) ApplyTheme(s.Theme);
        for (int k = 0; k < signals.Count; k++) signals[k].sig.IsVisible = !s.HiddenIndicators.Contains(k);
        Refresh();
    }

    public void ApplyTheme(ChartTheme t)
    {
        Theme = t;
        foreach (var p in new[] { Price, Rsi })
        {
            if (t == ChartTheme.Dark)
            {
                p.FigureBackground.Color = Color.FromHex("#131722"); p.DataBackground.Color = Color.FromHex("#131722");
                p.Axes.Color(Color.FromHex("#b2b5be")); p.Grid.MajorLineColor = Color.FromHex("#2a2e39");
            }
            else
            {
                p.FigureBackground.Color = Colors.White; p.DataBackground.Color = Colors.White;
                p.Axes.Color(Color.FromHex("#333333")); p.Grid.MajorLineColor = Color.FromHex("#e6e6e6");
            }
        }
        cross.LineColor = rsiCross.LineColor = t == ChartTheme.Dark ? Color.FromHex("#9598a1") : Colors.Gray;
    }

    public void SetCrosshair(Coordinates? c)
    {
        if (c is null) { cross.IsVisible = rsiCross.IsVisible = false; return; }
        double x = Math.Round(c.Value.X);
        cross.Position = new Coordinates(x, c.Value.Y); rsiCross.X = x;
        cross.IsVisible = rsiCross.IsVisible = true;
        // price label on the crosshair: TradingView-style value tags are drawn by Crosshair's axis labels
        cross.VerticalLine.Text = FormatIndex(x); cross.HorizontalLine.Text = c.Value.Y.ToString("F2");
    }

    public void UpdatedTail(bool appended)
    {
        var x = Price.Axes.Bottom.Range; int n = Model.Bars.Count;
        if (appended && x.Max >= n - 3) Price.Axes.SetLimitsX(x.Min + 1, x.Max + 1); // keep following the live edge
    }

    public void ApplyDrawings(IEnumerable<DrawingChange> changes)
    {
        foreach (var c in changes)
        {
            if (drawings.Remove(c.Id, out var old)) { Price.Remove(old); Rsi.Remove(old); }
            if (!c.Removed) AddDrawing(c.Item!);
        }
    }

    void AddDrawing(Drawing d)
    {
        var plot = d.Pane == 0 ? Price : Rsi;
        double x1 = Model.Bars.IndexOf(d.T1), x2 = Model.Bars.IndexOf(d.T2);
        if (d.Kind == DrawingKind.Line)
        {
            var lp = plot.Add.Line(x1, d.V1, x2, d.V2); lp.LineWidth = 2; lp.LineColor = Color.FromHex(d.Color); lp.MarkerSize = 0;
            drawings[d.Id] = lp;
        }
        else
        {
            var tx = plot.Add.Text(d.Text, x2, d.V2); tx.FontColor = Color.FromHex(d.Color); tx.FontSize = 12; tx.OffsetY = 4;
            drawings[d.Id] = tx;
        }
    }

    /// <summary>Custom interaction through ScottPlot's supported extension point (runs identically in MAUI and WASM).</summary>
    sealed class CrosshairResponse(SpFinancialChart chart) : IUserActionResponse
    {
        public void ResetState(IPlotControl plotControl) { }
        public ResponseInfo Execute(IPlotControl control, IUserAction action, KeyboardState keys)
        {
            if (action is not global::ScottPlot.Interactivity.UserActions.MouseMove mm) return ResponseInfo.NoActionRequired;
            var plot = control.Multiplot.GetPlotAtPixel(mm.Pixel);
            if (plot is null) { chart.SetCrosshair(null); return ResponseInfo.Refresh; }
            var c = plot.GetCoordinates(mm.Pixel);
            double y = plot == chart.Price ? c.Y : chart.Price.Axes.GetLimits().VerticalCenter;
            chart.SetCrosshair(new Coordinates(c.X, y));
            return ResponseInfo.Refresh;
        }
    }
}
