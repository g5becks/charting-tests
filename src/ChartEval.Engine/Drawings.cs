namespace ChartEval.Engine;

public enum DrawingKind { Line, Label }

/// <summary>Library-neutral programmable drawing (the future Pine-style line.new/label.new output).</summary>
public sealed record Drawing(int Id, DrawingKind Kind, int Pane, long T1, double V1, long T2, double V2, string Text, string Color);

public readonly record struct DrawingChange(int Id, Drawing? Item)
{
    public bool Removed => Item is null;
}

public sealed class DrawingSet
{
    readonly Dictionary<int, Drawing> _items = new();
    int _nextId = 1;
    public IReadOnlyCollection<Drawing> Items => _items.Values;
    public int NewId() => _nextId++;

    public DrawingChange Upsert(Drawing d) { _items[d.Id] = d; return new(d.Id, d); }
    public DrawingChange Remove(int id) { _items.Remove(id); return new(id, null); }
    public Drawing? Get(int id) => _items.GetValueOrDefault(id);
}

public static class DivergenceDetector
{
    /// <summary>Simple pivot-based RSI divergence scan over the most recent bars. Emits at most maxCount divergences
    /// (each = price line + RSI line + label) so the drawing workload is identical for every dataset size.</summary>
    public static void Detect(OhlcvSeries s, Indicator rsi, DrawingSet set, int maxCount = 8, int window = 4000, int lb = 5)
    {
        int n = s.Count;
        int start = Math.Max(lb + rsi.WarmUp, n - window);
        var lows = new List<int>(); var highs = new List<int>();
        var lo = s.Low.ReadOnlySpan; var hi = s.High.ReadOnlySpan; var r = rsi.Values.ReadOnlySpan;
        for (int i = start; i < n - lb; i++)
        {
            bool isLow = true, isHigh = true;
            for (int k = i - lb; k <= i + lb && (isLow || isHigh); k++)
            {
                if (k == i) continue;
                if (lo[k] <= lo[i]) isLow = false;
                if (hi[k] >= hi[i]) isHigh = false;
            }
            if (isLow) lows.Add(i);
            if (isHigh) highs.Add(i);
        }
        var found = new List<(int a, int b, bool bull)>();
        for (int j = 1; j < lows.Count; j++)
        {
            int a = lows[j - 1], b = lows[j];
            if (b - a <= 80 && lo[b] < lo[a] && r[b] > r[a]) found.Add((a, b, true));
        }
        for (int j = 1; j < highs.Count; j++)
        {
            int a = highs[j - 1], b = highs[j];
            if (b - a <= 80 && hi[b] > hi[a] && r[b] < r[a]) found.Add((a, b, false));
        }
        foreach (var (a, b, bull) in found.OrderBy(f => f.b).TakeLast(maxCount))
        {
            var t = s.Time.ReadOnlySpan;
            string col = bull ? "#26a69a" : "#ef5350";
            double pa = bull ? lo[a] : hi[a], pb = bull ? lo[b] : hi[b];
            set.Upsert(new Drawing(set.NewId(), DrawingKind.Line, 0, t[a], pa, t[b], pb, "", col));
            set.Upsert(new Drawing(set.NewId(), DrawingKind.Line, 1, t[a], r[a], t[b], r[b], "", col));
            set.Upsert(new Drawing(set.NewId(), DrawingKind.Label, 0, t[b], pb, t[b], pb, bull ? "Bull div" : "Bear div", col));
        }
    }
}
