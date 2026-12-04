using ChartEval.Engine;
namespace Fin.Core;

public enum ChartTheme { Light, Dark }

/// <summary>Host-neutral application state shared by Razor UI and chart integrations (same instance in Hybrid;
/// per-runtime instance in Blazor Web, synchronised through the server).</summary>
public sealed class WorkspaceState
{
    public string Symbol { get; private set; } = "AAPL";
    public int TimeframeMinutes { get; private set; } = 5;
    public ChartTheme Theme { get; private set; } = ChartTheme.Light;
    public int Candles { get; set; } = 10_000;
    public int IndicatorCount { get; set; } = 4;
    public HashSet<int> HiddenIndicators { get; } = new();
    public bool ChartsOccluded { get; private set; }
    public event Action<string>? Changed;   // argument = what changed

    public void SetSymbol(string s) { Symbol = s; Changed?.Invoke("symbol"); }
    public void SetTimeframe(int m) { TimeframeMinutes = m; Changed?.Invoke("timeframe"); }
    public void SetTheme(ChartTheme t) { Theme = t; Changed?.Invoke("theme"); }
    public void ToggleIndicator(int k) { if (!HiddenIndicators.Remove(k)) HiddenIndicators.Add(k); Changed?.Invoke("indicators"); }
    /// <summary>Hybrid only: HTML overlays (dialogs/menus) cannot draw above native views, so charts are hidden meanwhile.</summary>
    public void SetOccluded(bool v) { ChartsOccluded = v; Changed?.Invoke("occlusion"); }

    public ChartModel BuildModel() => ChartModel.Create(Candles, IndicatorCount, SeedFor(Symbol, TimeframeMinutes));
    public static ulong SeedFor(string symbol, int tf) { ulong h = 1469598103934665603; foreach (var c in symbol + tf) { h ^= c; h *= 1099511628211; } return h; }
}
