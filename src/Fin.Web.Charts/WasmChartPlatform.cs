using Fin.Core;
using Fin.UI;
using Microsoft.JSInterop;
namespace Fin.Web.Charts;

/// <summary>Display-frame clock: requestAnimationFrame + post-frame task (resolves after the frame is produced).</summary>
public sealed class RafClock(IJSRuntime js) : IFrameClock
{
    public async Task NextFrameAsync() => await js.InvokeVoidAsync("finAfterPaint");
}

public sealed class WasmChartPlatform(IJSRuntime js) : IChartPlatform
{
    IJSInProcessRuntime Sync => (IJSInProcessRuntime)js;
    public string Name => "wasm";
    public string Renderer => Sync.Invoke<string>("finRuntimeInfo");
    public Type ChartComponent => typeof(WasmChart);
    public IFrameClock Clock { get; } = new RafClock(js);
    public double CpuMs() => 0; // not observable from inside the browser sandbox; sampled externally (renderer process CPU)
    public double SinceStartMs() => Sync.Invoke<double>("finNow");
    public object? MemoryExtras() => Sync.Invoke<Dictionary<string, double?>>("finMemory").ToDictionary(k => k.Key, k => (object?)k.Value);
    public async Task WriteResultAsync(string name, string json) => await js.InvokeVoidAsync("finWriteResult", name, json);
    public void Done() => Sync.InvokeVoid("finDone");
}
