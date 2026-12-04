using ChartEval.Engine;
using Microsoft.JSInterop;

namespace ChartEval.Charts.Bench;

/// <summary>Uniform surface the harness drives. Every method returns only after the change is painted.</summary>
public interface IBenchChart
{
    string Library { get; }
    Task LoadAsync(ChartModel model, int visibleBars);
    Task LastBarChangedAsync(bool appended);
    Task IndicatorReplacedAsync(int k);
    Task DrawingsChangedAsync(IReadOnlyList<DrawingChange> changes);
    /// <summary>JS object exposing setView(from,to) / crosshair(fx,fy) for browser-initiated interaction tests.</summary>
    ValueTask<IJSObjectReference> GetInteractionHandleAsync();
    /// <summary>Bytes this adapter explicitly marshalled to the browser (payload level, excludes framework overhead).</summary>
    long PayloadBytes { get; }
}

public interface IBenchResultSink
{
    string HostName { get; }
    Task WriteAsync(string name, string json);
    void Done();
}

public sealed record JsInfo(double Dpr, string Ua, double W, double H);
public sealed record IpcCounters(double InBytes, double OutBytes, double InMsgs, double OutMsgs, string Transport);
public sealed record JsMem(double? JsHeapUsed, double? JsHeapTotal, int DomNodes, int PaintTimeouts, string[] Errors);
public sealed record FrameStats(int Frames, double? P50, double? P95, double? P99, double? Max, int Over34ms, int Over50ms, double? LongTaskMs);
public sealed record InteractionTimes(double[] Pan, double[] Zoom, double[] Crosshair);

public static class Libs
{
    public static Type? ChartType(string lib) => lib switch
    {
        "lwc" => typeof(Charts.LwcChart),
        "radzen" => typeof(Charts.RadzenFinChart),
        "scottplot" => typeof(Charts.ScottPlotImageChart),
        _ => null,
    };
}
