using System.Diagnostics;
using ChartEval.Engine;
namespace Fin.Core;

/// <summary>Platform service: resolves after the next display frame (CADisplayLink on Mac Catalyst, rAF in the browser).</summary>
public interface IFrameClock { Task NextFrameAsync(); }

/// <summary>A chart under test. Implemented ONCE per library (platform-neutral) on top of the library's own control
/// interface (ScottPlot IPlotControl / LiveCharts ICartesianChartView). Every method returns after the frame that
/// shows the change has been rendered; the runner then waits one more display frame (presentation).</summary>
public interface IBenchTarget
{
    string Library { get; }
    string Renderer { get; }
    Task LoadAsync(ChartModel model, int visible);
    Task PanStepAsync(int i);           // simulated mouse drag, one move event
    Task PanEndAsync();
    Task ZoomStepAsync(int i);          // simulated wheel notch at chart centre
    Task CrosshairAsync(double fx, double fy);  // simulated mouse move (crosshair / tooltip)
    Task UpdateLastAsync(bool appended);
    Task IndicatorReplacedAsync(int k);
    Task IndicatorVisibilityAsync(int k, bool visible);
    Task ThemeAsync(ChartTheme theme);
    Task DrawingsAsync(IReadOnlyList<DrawingChange> changes);
    /// <summary>Library-reported CPU cost of drawing the most recent frame (NaN when the library does not expose it).</summary>
    double LastRenderCostMs { get; }
}

public sealed class PhaseResult
{
    public string Name { get; set; } = "";
    public List<double> Ms { get; set; } = new();
    /// <summary>Request -> library reports frame rendered (sub-frame resolution; excludes waiting for presentation).</summary>
    public List<double> RenderedMs { get; set; } = new();
    /// <summary>Library-reported draw cost of the frame (excludes waiting for the display cycle).</summary>
    public List<double> CostMs { get; set; } = new();
    public long AllocBytes { get; set; }
    public int Gen0 { get; set; }
    public int Gen2 { get; set; }
    public double GcPauseMs { get; set; }
    public double CpuMs { get; set; }
    public double WallMs { get; set; }
    public double StartEpochMs { get; set; }
    public object? Extra { get; set; }
    public Dictionary<string, double> Summary => Stats(Ms);
    public static Dictionary<string, double> Stats(List<double> xs)
    {
        if (xs.Count == 0) return new() { ["count"] = 0 };
        var s = xs.OrderBy(x => x).ToArray();
        double Q(double p) => s[Math.Min(s.Length - 1, (int)Math.Floor(p * s.Length))];
        return new() { ["count"] = s.Length, ["median"] = Q(0.5), ["p95"] = Q(0.95), ["p99"] = Q(0.99), ["max"] = s[^1], ["mean"] = s.Average() };
    }
}

/// <summary>Scenario runner shared verbatim by Mac Catalyst and WebAssembly.</summary>
public sealed class BenchRunner(IFrameClock clock, Func<double> cpuMs)
{
    public List<PhaseResult> Phases { get; } = new();
    public List<object> Memory { get; } = new();
    public Action<string>? Status;

    public IBenchTarget? Target { get; set; }
    public async Task<PhaseResult> Phase(string name, int count, int warm, Func<int, Task> op)
    {
        Status?.Invoke(name);
        for (int w = 0; w < warm; w++) { await op(-1 - w); await clock.NextFrameAsync(); }
        var p = Begin(name);
        for (int i = 0; i < count; i++)
        {
            var sw = Stopwatch.StartNew();
            await op(i);
            p.RenderedMs.Add(sw.Elapsed.TotalMilliseconds);
            if (Target is { } tt && !double.IsNaN(tt.LastRenderCostMs)) p.CostMs.Add(tt.LastRenderCostMs);
            await clock.NextFrameAsync();  // user-visible: the rendered frame has been presented
            p.Ms.Add(sw.Elapsed.TotalMilliseconds);
        }
        End(p);
        return p;
    }

    PhaseResult Begin(string name) => new()
    {
        Name = name, StartEpochMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), AllocBytes = GC.GetTotalAllocatedBytes(false),
        Gen0 = GC.CollectionCount(0), Gen2 = GC.CollectionCount(2), GcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds, CpuMs = cpuMs(),
    };
    void End(PhaseResult p)
    {
        p.WallMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - p.StartEpochMs;
        p.AllocBytes = GC.GetTotalAllocatedBytes(false) - p.AllocBytes; p.Gen0 = GC.CollectionCount(0) - p.Gen0; p.Gen2 = GC.CollectionCount(2) - p.Gen2;
        p.GcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds - p.GcPauseMs; p.CpuMs = cpuMs() - p.CpuMs;
        Phases.Add(p);
    }

    /// <summary>Continuous interaction: one simulated input per display frame; records presented frame intervals.</summary>
    public async Task<PhaseResult> Continuous(string name, int frames, Func<int, Task> op)
    {
        Status?.Invoke(name);
        var p = Begin(name);
        var last = Stopwatch.GetTimestamp();
        for (int i = 0; i < frames; i++)
        {
            await op(i);   // inject the next input as soon as the previous one has been rendered (input rate >= frame rate)
            if (Target is { } tt && !double.IsNaN(tt.LastRenderCostMs)) p.CostMs.Add(tt.LastRenderCostMs);
            var now = Stopwatch.GetTimestamp();
            p.Ms.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds); last = now;
        }
        End(p);
        p.Extra = new Dictionary<string, object?> { ["fps"] = frames / (p.WallMs / 1000.0) };
        return p;
    }

    /// <summary>Fixed-rate streaming; latency = tick to presented frame.</summary>
    public async Task<PhaseResult> Stream(string name, int hz, double seconds, ChartModel m, IBenchTarget t)
    {
        Status?.Invoke(name);
        var p = Begin(name);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1000.0 / hz));
        var total = Stopwatch.StartNew(); int tick = 0;
        while (total.Elapsed.TotalSeconds < seconds && await timer.WaitForNextTickAsync())
        {
            var sw = Stopwatch.StartNew();
            bool append = ++tick % 10 == 0;
            if (append) m.AppendBar(); else m.UpdateLastBar();
            await t.UpdateLastAsync(append);
            p.RenderedMs.Add(sw.Elapsed.TotalMilliseconds);
            await clock.NextFrameAsync();
            p.Ms.Add(sw.Elapsed.TotalMilliseconds);
        }
        End(p);
        Fin.Core.Trace.Write($"STREAM {name} done ticks={tick}");
        p.Extra = new Dictionary<string, object?> { ["targetHz"] = hz, ["achievedHz"] = tick / total.Elapsed.TotalSeconds };
        return p;
    }

    public void Snapshot(string label, object? extra = null)
    {
        // NB: no GC.WaitForPendingFinalizers(): on Mac Catalyst it can deadlock the UI thread when finalizers of
        // native-backed objects (Skia/NSObject) need that thread.
        Fin.Core.Trace.Write("SNAPSHOT " + label);
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        Fin.Core.Trace.Write("SNAPSHOT gc done " + label);
        var gi = GC.GetGCMemoryInfo();
        Memory.Add(new Dictionary<string, object?> { ["label"] = label, ["atMs"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["managedHeap"] = GC.GetTotalMemory(false),
            ["gcHeapSize"] = gi.HeapSizeBytes, ["committed"] = gi.TotalCommittedBytes, ["gen0Count"] = GC.CollectionCount(0), ["gen2Count"] = GC.CollectionCount(2),
            ["pauseMs"] = GC.GetTotalPauseDuration().TotalMilliseconds, ["extra"] = extra });
    }

    /// <summary>The standard scenario (same for every library/platform).</summary>
    public async Task RunStandard(IBenchTarget t, Func<ChartModel> makeModel, int visible, Func<Task<IBenchTarget>>? recreate = null, bool quick = false)
    {
        Target = t;
        int reps = quick ? 5 : 30;
        var model = makeModel();
        Snapshot("model-only");
        var load = Begin("load-first");
        var sw = Stopwatch.StartNew(); await t.LoadAsync(model, visible); await clock.NextFrameAsync();
        load.Ms.Add(sw.Elapsed.TotalMilliseconds); End(load);
        await Phase("load-warm", quick ? 1 : 3, 0, async _ => await t.LoadAsync(model, visible));
        Snapshot("after-load");
        await Phase("pan", reps, 3, i => t.PanStepAsync(i)); await t.PanEndAsync();
        await Phase("zoom", reps, 3, i => t.ZoomStepAsync(i));
        await Phase("crosshair", reps, 3, i => t.CrosshairAsync(0.1 + 0.8 * ((i * 37 + 100) % 100) / 100.0, 0.2 + 0.5 * ((i * 7 + 70) % 10) / 10.0));
        await Continuous("pan-continuous", quick ? 30 : 120, i => t.PanStepAsync(i)); await t.PanEndAsync();
        await Phase("update-last", reps, 3, async _ => { model.UpdateLastBar(); await t.UpdateLastAsync(false); });
        await Phase("append", reps, 3, async _ => { model.AppendBar(); await t.UpdateLastAsync(true); });
        int k = model.Indicators.Count > 1 ? 1 : 0;
        await Phase("indicator-recompute", quick ? 3 : 10, 1, async _ => { model.TweakIndicator(k); await t.IndicatorReplacedAsync(k); });
        await Phase("indicator-visibility", quick ? 4 : 10, 2, async i => await t.IndicatorVisibilityAsync(k, i % 2 == 1));
        await Phase("theme", quick ? 4 : 10, 2, async i => await t.ThemeAsync(i % 2 == 0 ? ChartTheme.Dark : ChartTheme.Light));
        var b = model.Bars; int id = 0;
        await Phase("drawing-add", quick ? 4 : 10, 0, async i =>
        {
            int n = b.Count, l = model.Drawings.NewId(), lb = model.Drawings.NewId();
            var line = new Drawing(l, DrawingKind.Line, 0, b.Time[n - 40 - i * 7], b.Close[n - 40 - i * 7], b.Time[n - 5], b.Close[n - 5] * 1.002, "", "#ff9800");
            id = l;
            await t.DrawingsAsync([model.Drawings.Upsert(line), model.Drawings.Upsert(line with { Id = lb, Kind = DrawingKind.Label, Text = "lbl " + lb })]);
        });
        await Phase("drawing-modify", reps, 2, async i =>
        {
            var d = model.Drawings.Get(id)!;
            await t.DrawingsAsync([model.Drawings.Upsert(d with { V2 = d.V2 * (1 + 0.001 * ((i % 5) - 2)) })]);
        });
        await Phase("symbol-switch", quick ? 2 : 5, 1, async i => { model = makeModel(); await t.LoadAsync(model, visible); });
        Snapshot("after-ops");
        foreach (var hz in new[] { 10, 30 }) await Stream($"stream-{hz}hz", hz, quick ? 2 : 5, model, t);
        Snapshot("after-stream");
    }
}
