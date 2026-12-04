using ChartEval.Engine;
using Fin.Core;
namespace Fin.UI;

/// <summary>The ONLY thing a host must provide to run the shared UI: which component renders a chart slot,
/// a display-frame clock, and a few process metrics. Implemented by Fin.Maui (native views) and Fin.Web.Charts (WASM).</summary>
public interface IChartPlatform
{
    string Name { get; }
    string Renderer { get; }
    Type ChartComponent { get; }
    IFrameClock Clock { get; }
    double CpuMs();
    double SinceStartMs();
    object? MemoryExtras();
    Task WriteResultAsync(string name, string json);
    void Done();
}

/// <summary>Parameters every platform chart component accepts (passed by ChartSlot).</summary>
public static class ChartSlotParams
{
    public static Dictionary<string, object?> Of(string slotId, string library, ChartModel? model, int visible, Action<IBenchTarget>? onReady) => new()
    {
        ["SlotId"] = slotId, ["Library"] = library, ["Model"] = model, ["Visible"] = visible, ["OnReady"] = onReady,
    };
}
