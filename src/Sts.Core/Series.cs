using ChartEval.Engine;
namespace Sts.Core;

public enum Timeframe { M5, M15, H1, D1 }

public static class Tf
{
    public static int Seconds(Timeframe tf) => tf switch { Timeframe.M5 => 300, Timeframe.M15 => 900, Timeframe.H1 => 3600, _ => 86400 };
    public static string Label(Timeframe tf) => tf switch { Timeframe.M5 => "5m", Timeframe.M15 => "15m", Timeframe.H1 => "1h", _ => "1D" };
    const long Open = 9 * 3600 + 30 * 60, Close = 16 * 3600;

    /// <summary>Next bar open inside 09:30-16:00 Mon-Fri sessions (intraday) or next weekday (daily). Discontinuous time.</summary>
    public static long Next(long t, Timeframe tf)
    {
        int step = Seconds(tf);
        long day = Math.DivRem(t, 86400, out long tod);
        if (tf == Timeframe.D1) { day++; tod = Open; }
        else
        {
            tod += step;
            if (tod >= Close) { day++; tod = Open; }
        }
        while (true)
        {
            var dow = DateTimeOffset.FromUnixTimeSeconds(day * 86400).DayOfWeek;
            if (dow is DayOfWeek.Saturday or DayOfWeek.Sunday) day++; else break;
        }
        return day * 86400 + tod;
    }

    public static bool IsSessionStart(long t) => t % 86400 == Open;
}

/// <summary>Deterministic synthetic market data per symbol/timeframe (stand-in for the STS market-data store).</summary>
public static class MarketData
{
    public static readonly string[] Symbols = ["AAPL", "MSFT", "NVDA", "AMZN", "META", "TSLA", "SPY", "QQQ", "AMD", "NFLX", "GOOGL", "JPM"];

    public static ulong Seed(string symbol, Timeframe tf)
    {
        ulong h = 1469598103934665603UL;
        foreach (var ch in symbol) { h ^= ch; h *= 1099511628211UL; }
        return h ^ (ulong)((int)tf + 1) * 0x9E3779B97F4A7C15UL;
    }

    public static OhlcvSeries Generate(string symbol, Timeframe tf, int count)
    {
        var rng = new Rng(Seed(symbol, tf));
        var s = new OhlcvSeries(count + 4096);
        long t = new DateTimeOffset(1985, 1, 2, 9, 30, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        double price = 20 + (Seed(symbol, tf) % 400);
        double vol = tf == Timeframe.D1 ? 0.012 : tf == Timeframe.H1 ? 0.004 : 0.002;
        for (int i = 0; i < count; i++)
        {
            var (o, h, l, c, v) = NextBar(rng, price, vol);
            s.Add(t, o, h, l, c, v);
            price = c; t = Tf.Next(t, tf);
        }
        return s;
    }

    public static (double o, double h, double l, double c, double v) NextBar(Rng r, double prev, double vol)
    {
        double o = prev * (1 + r.NextGaussian() * vol * 0.2);
        double c = o * (1 + r.NextGaussian() * vol + 0.00001);
        double h = Math.Max(o, c) * (1 + Math.Abs(r.NextGaussian()) * vol * 0.5);
        double l = Math.Min(o, c) * (1 - Math.Abs(r.NextGaussian()) * vol * 0.5);
        double v = 1000 + r.NextDouble() * 4000 + Math.Abs(r.NextGaussian()) * 3000;
        return (o, h, l, c, v);
    }
}
