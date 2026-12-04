using Fin.Core;
#if HAS_SCOTTPLOT
using Fin.Sp;
using ScottPlot.Maui;
#endif
#if HAS_LIVECHARTS
using Fin.Lc;
using LiveChartsCore.SkiaSharpView.Maui;
#endif
namespace Fin.Maui;

/// <summary>
/// Owns the native chart views that sit in MainPage's overlay layer, keeps each one aligned with its Razor
/// placeholder, forwards shared WorkspaceState (theme, indicators), and hides charts while an HTML overlay is open
/// (a WKWebView cannot draw HTML above a sibling native view).
/// </summary>
public sealed class NativeChartHost
{
    readonly WorkspaceState state;
    AbsoluteLayout? overlay;
    readonly Dictionary<string, Entry> entries = new();
    sealed class Entry
    {
        public required View View; public required IBenchTarget Target; public required Action<WorkspaceState> Apply; public Action? Dispose;
        public bool Visible; public TaskCompletionSource Sized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public NativeChartHost(WorkspaceState state)
    {
        this.state = state;
        state.Changed += what => MainThread.BeginInvokeOnMainThread(() =>
        {
            foreach (var e in entries.Values)
            {
                if (what == "occlusion") e.View.IsVisible = e.Visible && !state.ChartsOccluded;
                else e.Apply(state);
            }
        });
    }

    public void AttachOverlay(AbsoluteLayout o) => overlay = o;
    public View? WebView { get; set; }

    /// <summary>Snapshot of native views for the integration checks.</summary>
    public Dictionary<string, object?> Describe() => new()
    {
        ["count"] = entries.Count,
        ["overlayChildren"] = overlay?.Children.Count ?? -1,
        ["views"] = entries.Select(kv => (object?)new Dictionary<string, object?>
        {
            ["id"] = kv.Key, ["visible"] = kv.Value.View.IsVisible, ["bounds"] = AbsoluteLayout.GetLayoutBounds(kv.Value.View).ToString(),
            ["actual"] = kv.Value.View.Frame.ToString(), ["handler"] = kv.Value.View.Handler is not null,
        }).ToList(),
    };

    /// <summary>Native hit-test at the centre of each chart and at the HTML toolbar (UIKit hitTest:withEvent:).</summary>
    public Dictionary<string, object?> HitTest()
    {
        var res = new Dictionary<string, object?>();
        var root = (overlay?.Parent as VisualElement)?.Handler?.PlatformView as UIKit.UIView;
        if (root is null) return res;
        foreach (var (id, e) in entries)
        {
            var f = e.View.Frame; var hit = root.HitTest(new CoreGraphics.CGPoint(f.Center.X, f.Center.Y), null);
            res[id] = hit?.GetType().Name;
        }
        var top = root.HitTest(new CoreGraphics.CGPoint(20, 20), null);
        res["toolbar(20,20)"] = top?.GetType().Name + (top is WebKit.WKWebView ? " (WKWebView)" : top?.Superview is WebKit.WKWebView ? " (inside WKWebView)" : "");
        return res;
    }
    public int Count => entries.Count;

    public Task<IBenchTarget> CreateAsync(string id, string lib) => MainThread.InvokeOnMainThreadAsync(() =>
    {
        Trace.Write($"HOST create {id} {lib} mainThread={MainThread.IsMainThread} overlay={(overlay is null ? "null" : "ok")}");
        var e = lib switch
        {
#if HAS_LIVECHARTS
            "livecharts" => CreateLiveCharts(),
#endif
#if HAS_SCOTTPLOT
            "scottplot" => CreateScottPlot(),
#endif
            _ => Unsupported(lib),
        };
        e.View.IsVisible = false;
        AbsoluteLayout.SetLayoutBounds(e.View, new Rect(0, 0, 1, 1));
        e.View.SizeChanged += (_, _) => { if (e.View.Width > 10 && e.View.Height > 10) e.Sized.TrySetResult(); };
        if (Environment.GetEnvironmentVariable("CHARTEVAL_NOOVERLAY") != "1") overlay!.Children.Add(e.View);
        entries[id] = e;
        e.Apply(state);
        Trace.Write($"HOST created {id}");
        return e.Target;
    });

    static Entry Unsupported(string lib) => throw new NotSupportedException(lib + " is not compiled into this build");
    public Task WhenSizedAsync(string id) => entries[id].Sized.Task.WaitAsync(TimeSpan.FromSeconds(30));

    public void Layout(string id, double x, double y, double w, double h, bool visible) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (!entries.TryGetValue(id, out var e)) return;
        Trace.Write($"HOST layout {id} {x:F0},{y:F0} {w:F0}x{h:F0} vis={visible}");
        AbsoluteLayout.SetLayoutBounds(e.View, new Rect(x, y, Math.Max(1, w), Math.Max(1, h)));
        e.Visible = visible;
        e.View.IsVisible = visible && !state.ChartsOccluded;
    });

    public Task RemoveAsync(string id) => MainThread.InvokeOnMainThreadAsync(() =>
    {
        if (!entries.Remove(id, out var e)) return;
        overlay!.Children.Remove(e.View);
        e.Dispose?.Invoke();
        e.View.Handler?.DisconnectHandler();   // release the platform view (UIView / SKCanvasView backing store)
    });

#if HAS_SCOTTPLOT
    static Entry CreateScottPlot()
    {
        var view = new MauiPlot();
        var chart = new SpFinancialChart();
        chart.Attach(view);
        var target = new SpBenchTarget(chart, "ScottPlot.Maui MauiPlot (SKCanvasView, CPU raster)", () => ((float)view.Width, (float)view.Height));
        return new Entry { View = view, Target = target, Apply = s => chart.Apply(s) };
    }
#endif

#if HAS_LIVECHARTS
    static Entry CreateLiveCharts()
    {
        var chart = new LcFinancialChart();
        var price = new CartesianChart { Series = chart.PriceSeries, XAxes = chart.PriceX, YAxes = chart.PriceY, Sections = chart.PriceSections, TooltipPosition = LiveChartsCore.Measure.TooltipPosition.Hidden };
        var rsi = new CartesianChart { Series = chart.RsiSeries, XAxes = chart.RsiX, YAxes = chart.RsiY, Sections = chart.RsiSections, TooltipPosition = LiveChartsCore.Measure.TooltipPosition.Hidden };
        chart.Attach(price); chart.Attach(rsi);
        void Bg() { var c = chart.Background; price.BackgroundColor = rsi.BackgroundColor = Color.FromRgba(c.Red, c.Green, c.Blue, c.Alpha); }
        chart.ThemeChanged += Bg; Bg();
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(new GridLength(170)) } };
        grid.Add(price, 0, 0); grid.Add(rsi, 0, 1);
        var renderer = LiveChartsCore.LiveCharts.RenderingSettings.UseGPU ? "LiveCharts MAUI CartesianChart (SKGLView, GPU)" : "LiveCharts MAUI CartesianChart (SKCanvasView, CPU raster)";
        var target = new LcBenchTarget(chart, price, rsi, renderer);
        return new Entry { View = grid, Target = target, Apply = s => chart.Apply(s), Dispose = () => { chart.Detach(price); chart.Detach(rsi); } };
    }
#endif
}
