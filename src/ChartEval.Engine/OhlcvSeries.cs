namespace ChartEval.Engine;

/// <summary>Columnar OHLCV storage. Time = exchange-local wall-clock encoded as unix seconds.</summary>
public sealed class OhlcvSeries
{
    public const int BarSeconds = 300; // 5-minute bars
    static readonly long SessionOpen = 9 * 3600 + 30 * 60, SessionClose = 16 * 3600;

    public NumBuffer<long> Time { get; }
    public NumBuffer<double> Open { get; }
    public NumBuffer<double> High { get; }
    public NumBuffer<double> Low { get; }
    public NumBuffer<double> Close { get; }
    public NumBuffer<double> Volume { get; }

    public OhlcvSeries(int capacity)
    {
        Time = new(capacity); Open = new(capacity); High = new(capacity);
        Low = new(capacity); Close = new(capacity); Volume = new(capacity);
    }

    public int Count => Close.Count;

    public void Add(long t, double o, double h, double l, double c, double v)
    {
        Time.Add(t); Open.Add(o); High.Add(h); Low.Add(l); Close.Add(c); Volume.Add(v);
    }

    /// <summary>Next 5-minute slot inside a 09:30-16:00 Mon-Fri session (discontinuous time axis).</summary>
    public static long NextTime(long t)
    {
        t += BarSeconds;
        long day = Math.DivRem(t, 86400, out long tod);
        if (tod >= SessionClose) { day++; tod = SessionOpen; }
        else if (tod < SessionOpen) tod = SessionOpen;
        while (true)
        {
            var dow = DateTimeOffset.FromUnixTimeSeconds(day * 86400).DayOfWeek;
            if (dow is DayOfWeek.Saturday or DayOfWeek.Sunday) day++; else break;
        }
        return day * 86400 + tod;
    }

    /// <summary>Binary search: index of the bar with the given time, or the nearest earlier bar.</summary>
    public int IndexOf(long t)
    {
        var span = Time.ReadOnlySpan;
        int i = span.BinarySearch(t);
        return i >= 0 ? i : Math.Max(0, ~i - 1);
    }
}

public static class DataGenerator
{
    public static readonly long Start = new DateTimeOffset(1990, 1, 2, 9, 30, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    public static OhlcvSeries Generate(int count, Rng rng, int extraCapacity = 8192)
    {
        var s = new OhlcvSeries(count + extraCapacity);
        long t = Start;
        double price = 100;
        for (int i = 0; i < count; i++)
        {
            var (o, h, l, c, v) = NextBar(rng, price);
            s.Add(t, o, h, l, c, v);
            price = c;
            t = OhlcvSeries.NextTime(t);
        }
        return s;
    }

    public static (double o, double h, double l, double c, double v) NextBar(Rng r, double prevClose)
    {
        double drift = 0.00002 * Math.Log(100 / prevClose);
        double o = prevClose * (1 + r.NextGaussian() * 0.0004);
        double c = o * (1 + r.NextGaussian() * 0.002 + drift);
        double h = Math.Max(o, c) * (1 + Math.Abs(r.NextGaussian()) * 0.001);
        double l = Math.Min(o, c) * (1 - Math.Abs(r.NextGaussian()) * 0.001);
        double v = 1000 + r.NextDouble() * 4000 + Math.Abs(r.NextGaussian()) * 3000;
        return (o, h, l, c, v);
    }
}
