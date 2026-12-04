using ChartEval.Engine;
using Sts.Core;
namespace Sts.Engine;

/// <summary>Panels read the one authoritative engine through this view; they never own market data or orders.</summary>
public sealed class MarketView(MarketEngine engine, EngineStore store, EngineMetrics m, EngineLease lease) : IMarketView
{
    public IReadOnlyList<string> Watchlist => engine.Options.Watchlist;
    public Quote GetQuote(string symbol)
    {
        var s = engine.Get(symbol, Timeframe.M5);
        using (s.Read())
        {
            var b = s.Bars; int n = b.Count; if (n == 0) return new Quote(symbol, double.NaN, 0, 0);
            double last = b.Close[n - 1], prev = b.Close[Math.Max(0, n - 79)];   // ~1 trading day of 5m bars
            return new Quote(symbol, last, prev == 0 ? 0 : (last / prev - 1) * 100, b.Time[n - 1]);
        }
    }
    public IReadOnlyList<OrderRow> RecentOrders(int max) => store.Recent(max);
    public IReadOnlyDictionary<string, double> Status()
    {
        var d = new Dictionary<string, double> { ["series"] = engine.SeriesCount, ["ticks"] = m.Ticks, ["evaluations"] = m.Evaluations, ["orders"] = m.OrdersSubmitted,
            ["duplicatesRejected"] = m.OrdersDuplicateRejected, ["dbWrites"] = m.DbWrites, ["leaseOwner"] = lease.IsOwner ? 1 : 0, ["subscribers"] = engine.All.Sum(x => x.Subscribers) };
        return d;
    }
}
