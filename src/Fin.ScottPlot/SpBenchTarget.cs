using ChartEval.Engine;
using Fin.Core;
using ScottPlot;
using ScottPlot.Interactivity.UserActions;
namespace Fin.Sp;

/// <summary>Platform-neutral benchmark adapter: drives the real ScottPlot input pipeline (UserInputProcessor.Process)
/// on whatever IPlotControl the host created, and completes when ScottPlot reports the frame rendered.</summary>
public sealed class SpBenchTarget(SpFinancialChart chart, string renderer, Func<(float w, float h)> size) : IBenchTarget
{
    public string Library => "scottplot";
    public string Renderer => renderer;
    public double LastRenderCostMs => chart.LastRenderMs;
    TaskCompletionSource? pending;
    bool dragging; float dragX;
    IPlotControl C => chart.Control!;

    Task Render(Action change)
    {
        var tcs = pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Done(RenderDetails _) { chart.Rendered -= Done; tcs.TrySetResult(); }
        chart.Rendered += Done;
        change();
        C.Refresh();
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    Pixel Px(double fx, double fy) { var (w, h) = size(); return new Pixel((float)(fx * w), (float)(fy * h * 0.7)); }

    public Task LoadAsync(ChartModel model, int visible) => Render(() => chart.Load(model, visible));
    public Task PanStepAsync(int i) => Render(() =>
    {
        if (!dragging) { dragging = true; dragX = (float)(size().w * 0.5); C.UserInputProcessor.Process(new LeftMouseDown(new Pixel(dragX, size().h * 0.35f))); }
        dragX += (i / 10) % 2 == 0 ? 15 : -15;
        C.UserInputProcessor.Process(new MouseMove(new Pixel(dragX, size().h * 0.35f)));
    });
    public Task PanEndAsync() { if (dragging) { dragging = false; C.UserInputProcessor.Process(new LeftMouseUp(new Pixel(dragX, size().h * 0.35f))); } return Task.CompletedTask; }
    public Task ZoomStepAsync(int i) => Render(() =>
    {
        var px = Px(0.5, 0.5);
        if (i % 2 == 0) C.UserInputProcessor.Process(new MouseWheelUp(px)); else C.UserInputProcessor.Process(new MouseWheelDown(px));
    });
    public Task CrosshairAsync(double fx, double fy) => Render(() => C.UserInputProcessor.Process(new MouseMove(Px(fx, fy))));
    public Task UpdateLastAsync(bool appended) => Render(() => chart.UpdatedTail(appended));
    public Task IndicatorReplacedAsync(int k) => Render(() => { });   // signals reference engine buffers directly
    public Task IndicatorVisibilityAsync(int k, bool visible) => Render(() => chart.SetIndicatorVisible(k, visible));
    public Task ThemeAsync(ChartTheme theme) => Render(() => chart.ApplyTheme(theme));
    public Task DrawingsAsync(IReadOnlyList<DrawingChange> changes) => Render(() => chart.ApplyDrawings(changes));
}
