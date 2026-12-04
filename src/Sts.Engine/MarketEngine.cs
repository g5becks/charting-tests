using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Sts.Core;
namespace Sts.Engine;

public sealed class EngineOptions
{
    public double TickHz { get; set; } = 5;
    public int HistoryBars { get; set; } = 50_000;
    public string DataDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "sts-engine");
    public string[] Watchlist { get; set; } = ["AAPL", "MSFT", "NVDA", "AMZN", "META", "TSLA", "SPY", "QQQ", "AMD", "NFLX", "GOOGL", "JPM"];
    public bool RunStrategies { get; set; } = true;
}

/// <summary>The engine's market-data side: owns every SharedSeries and applies market updates on its own loop,
/// independent of any UI. Series that nobody watches are not ticked.</summary>
public sealed class MarketEngine(EngineOptions options, EngineMetrics metrics) : BackgroundService, ISharedSourceProvider
{
    ISharedSource ISharedSourceProvider.Get(string symbol, Timeframe tf) => Get(symbol, tf);
    readonly ConcurrentDictionary<(string, Timeframe), Lazy<SharedSeries>> _series = new();
    public EngineOptions Options => options;
    public int SeriesCount => _series.Count;
    public IEnumerable<SharedSeries> All => _series.Values.Where(l => l.IsValueCreated).Select(l => l.Value);

    public SharedSeries Get(string symbol, Timeframe tf) =>
        _series.GetOrAdd((symbol, tf), k => new Lazy<SharedSeries>(() => new SharedSeries(k.Item1, k.Item2, options.HistoryBars))).Value;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew(); double due = 0;
        while (!ct.IsCancellationRequested)
        {
            double period = 1000.0 / Math.Max(0.1, options.TickHz);   // re-read each tick: the rate may change at runtime
            due += period; double wait = due - sw.Elapsed.TotalMilliseconds;
            if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait), ct).ConfigureAwait(false);
            metrics.RecordLag("tick", sw.Elapsed.TotalMilliseconds - due);
            if (sw.Elapsed.TotalMilliseconds - due > 5 * period) due = sw.Elapsed.TotalMilliseconds;   // don't burst after a stall (e.g. machine sleep)
            double stamp = ChartFeed.NowMs();
            foreach (var s in All)
                if (s.Subscribers > 0 || options.Watchlist.Contains(s.Symbol)) { s.ApplyTick(stamp); metrics.Ticks++; }
        }
    }
}
