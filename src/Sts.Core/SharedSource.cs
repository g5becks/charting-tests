using ChartEval.Engine;
namespace Sts.Core;

/// <summary>A series owned by someone else (the engine): bars, shared study computations and engine annotations.
/// ChartFeed reads it under the read lock and never mutates it.</summary>
/// <summary>Supplied by the engine host: one shared series per symbol/timeframe.</summary>
public interface ISharedSourceProvider { ISharedSource Get(string symbol, Timeframe tf); }

public readonly record struct Quote(string Symbol, double Last, double ChangePct, long Time);
public readonly record struct OrderRow(string Id, string Symbol, string Side, double Price, long Time);
/// <summary>Read-only view of the authoritative engine for UI panels (watchlist, positions, strategy monitor).</summary>
public interface IMarketView
{
    IReadOnlyList<string> Watchlist { get; }
    Quote GetQuote(string symbol);
    IReadOnlyList<OrderRow> RecentOrders(int max);
    IReadOnlyDictionary<string, double> Status();
}

public interface ISharedSource
{
    string Symbol { get; }
    Timeframe Timeframe { get; }
    OhlcvSeries Bars { get; }
    AnnotationSet Annotations { get; }
    IDisposable ReadLock();
    Study GetOrAddStudy(Study candidate);
    IDisposable Subscribe(Action<int, bool, double> onChanged);
}
