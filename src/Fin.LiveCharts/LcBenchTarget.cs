using System.Reflection;
using ChartEval.Engine;
using Fin.Core;
using LiveChartsCore;
using LiveChartsCore.Drawing;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
namespace Fin.Lc;

/// <summary>Platform-neutral benchmark adapter over the two ICartesianChartView instances the host created.
/// Pointer input goes through the same CartesianChartEngine entry points the MAUI/Blazor controls call
/// (InvokePointerDown/Move/Up are protected internal, so reflection is used - benchmark-only).
/// Completion = the motion canvas finished drawing a frame (CoreMotionCanvas.Validated).</summary>
public sealed class LcBenchTarget(LcFinancialChart chart, ICartesianChartView price, ICartesianChartView rsi, string renderer) : IBenchTarget
{
    public string Library => "livecharts";
    public string Renderer => renderer;
    public double LastRenderCostMs => double.NaN; // LiveCharts does not expose per-frame draw cost publicly
    static readonly MethodInfo Down = typeof(CartesianChartEngine).GetMethod("InvokePointerDown", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
    static readonly MethodInfo Move = typeof(CartesianChartEngine).GetMethod("InvokePointerMove", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
    static readonly MethodInfo Up = typeof(CartesianChartEngine).GetMethod("InvokePointerUp", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
    bool dragging; float dragX;

    async Task Render(Action change, bool both = true)
    {
        var tp = Frame(price); var tr = both ? Frame(rsi) : Task.CompletedTask;
        change();
        chart.Invalidate();
        await Task.WhenAll(tp, tr).WaitAsync(TimeSpan.FromSeconds(30));
    }

    static Task Frame(ICartesianChartView v)
    {
        var tcs = new TaskCreationOptions();
        var t = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Done(LiveChartsCore.Motion.CoreMotionCanvas _) { v.CoreCanvas.Validated -= Done; t.TrySetResult(); }
        v.CoreCanvas.Validated += Done;
        return t.Task;
    }

    LvcPoint Px(double fx, double fy) { var s = price.CoreChart.ControlSize; return new((float)(fx * s.Width), (float)(fy * s.Height)); }

    public Task LoadAsync(ChartModel model, int visible) => Render(() => chart.Load(model, visible));
    public Task PanStepAsync(int i) => Render(() =>
    {
        var y = price.CoreChart.ControlSize.Height * 0.5f;
        if (!dragging) { dragging = true; dragX = price.CoreChart.ControlSize.Width * 0.5f; Down.Invoke(price.Core, [new LvcPoint(dragX, y), false]); }
        dragX += (i / 10) % 2 == 0 ? 15 : -15;
        Move.Invoke(price.Core, [new LvcPoint(dragX, y)]);
    });
    public Task PanEndAsync() { if (dragging) { dragging = false; Up.Invoke(price.Core, [new LvcPoint(dragX, price.CoreChart.ControlSize.Height * 0.5f), false]); } return Task.CompletedTask; }
    public Task ZoomStepAsync(int i) => Render(() => price.Core.Zoom(ZoomAndPanMode.X, Px(0.5, 0.5), i % 2 == 0 ? ZoomDirection.ZoomIn : ZoomDirection.ZoomOut));
    public Task CrosshairAsync(double fx, double fy) => Render(() => Move.Invoke(price.Core, [Px(fx, fy)]), both: false);
    public Task UpdateLastAsync(bool appended) => Render(() => chart.UpdatedTail(appended));
    public Task IndicatorReplacedAsync(int k) => Render(() => { });
    public Task IndicatorVisibilityAsync(int k, bool visible) => Render(() => chart.SetIndicatorVisible(k, visible));
    public Task ThemeAsync(ChartTheme theme) => Render(() => chart.ApplyTheme(theme));
    public Task DrawingsAsync(IReadOnlyList<DrawingChange> changes) => Render(() => chart.ApplyDrawings(changes));
}
