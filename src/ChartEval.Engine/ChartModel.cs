namespace ChartEval.Engine;

/// <summary>Everything a chart needs, expressed only in engine types (no chart-library types).</summary>
public sealed class ChartModel
{
    static readonly string[] Palette = ["#2962ff", "#ff6d00", "#00bfa5", "#d500f9", "#ffd600", "#6d4c41", "#00b8d4", "#c51162", "#64dd17", "#304ffe"];

    public OhlcvSeries Bars { get; }
    public List<Indicator> Indicators { get; } = new();
    public DrawingSet Drawings { get; } = new();
    public Rng StreamRng { get; } = new(1234);
    public long Version { get; private set; }

    ChartModel(OhlcvSeries bars) => Bars = bars;

    /// <summary>Client-side model built from server-supplied bars and indicator values (no local computation).</summary>
    public static ChartModel FromParts(OhlcvSeries bars, IEnumerable<Indicator> indicators)
    {
        var m = new ChartModel(bars);
        m.Indicators.AddRange(indicators);
        if (m.Indicators.Count > 0) DivergenceDetector.Detect(m.Bars, m.Indicators[0], m.Drawings);
        return m;
    }

    /// <summary>Apply a server tick: update or append the forming bar and set indicator tail values.</summary>
    public bool ApplyTick(Tick t)
    {
        var b = Bars; int i = b.Count - 1;
        bool appended = t.Time > b.Time[i];
        if (appended) { b.Add(t.Time, t.Open, t.High, t.Low, t.Close, t.Volume); i++; }
        else { b.Open[i] = t.Open; b.High[i] = t.High; b.Low[i] = t.Low; b.Close[i] = t.Close; b.Volume[i] = t.Volume; }
        for (int k = 0; k < Indicators.Count && k < t.Indicators.Length; k++) { Indicators[k].UpdateTail(b); Indicators[k].Values[i] = t.Indicators[k]; }
        Version++;
        return appended;
    }

    public Tick LastAsTick(string symbol, double sentEpochMs, bool appended)
    {
        var b = Bars; int i = b.Count - 1;
        return new Tick(symbol, b.Time[i], b.Open[i], b.High[i], b.Low[i], b.Close[i], b.Volume[i], Indicators.Select(x => x.Values[i]).ToArray(), appended, sentEpochMs);
    }

    /// <param name="indicatorCount">Indicator 0 is always RSI(14) in pane 1; 1..N-1 are SMA overlays on the price pane
    /// (periods 10, 20, 50, then 17, 29, ...). N=4 is the "representative" chart: 3 MAs + RSI.</param>
    public static ChartModel Create(int candles, int indicatorCount, ulong seed = 42)
    {
        var m = new ChartModel(DataGenerator.Generate(candles, new Rng(seed)));
        m.Indicators.Add(new Rsi(14, "#7e57c2"));
        int[] periods = [10, 20, 50, .. Enumerable.Range(1, 40).Select(j => 5 + j * 12)];
        for (int k = 1; k < indicatorCount; k++)
            m.Indicators.Add(new Sma(periods[k - 1], Palette[(k - 1) % Palette.Length]));
        foreach (var ind in m.Indicators) ind.ComputeAll(m.Bars);
        DivergenceDetector.Detect(m.Bars, m.Indicators[0], m.Drawings);
        return m;
    }

    /// <summary>Simulates a trade tick: mutates the forming (last) candle and recomputes indicator tails.</summary>
    public void UpdateLastBar()
    {
        var b = Bars; int i = b.Count - 1;
        double c = b.Close[i] * (1 + StreamRng.NextGaussian() * 0.0005);
        b.Close[i] = c;
        if (c > b.High[i]) b.High[i] = c;
        if (c < b.Low[i]) b.Low[i] = c;
        b.Volume[i] += StreamRng.NextDouble() * 50;
        foreach (var ind in Indicators) ind.UpdateTail(b);
        Version++;
    }

    public void AppendBar()
    {
        var b = Bars; int i = b.Count - 1;
        var (o, h, l, c, v) = DataGenerator.NextBar(StreamRng, b.Close[i]);
        b.Add(OhlcvSeries.NextTime(b.Time[i]), o, h, l, c, v);
        foreach (var ind in Indicators) ind.UpdateTail(b);
        Version++;
    }

    public void TweakIndicator(int k) { Indicators[k].TweakParameter(Bars); Version++; }
}
