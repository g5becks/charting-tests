namespace ChartEval.Engine;

/// <summary>Indicator output = one NumBuffer&lt;double&gt; aligned 1:1 with bars (NaN during warm-up).</summary>
public abstract class Indicator(string name, int pane, string color)
{
    public string Name { get; protected set; } = name;
    public int Pane { get; } = pane;
    public string Color { get; } = color;
    public NumBuffer<double> Values { get; } = new(1024);
    public abstract int WarmUp { get; }
    public abstract void ComputeAll(OhlcvSeries s);
    /// <summary>Make Values.Count == bars.Count and recompute the last value only (O(1)/O(period)).</summary>
    public abstract void UpdateTail(OhlcvSeries s);
    /// <summary>Parameter change -&gt; full recompute (used by the "indicator values updated" scenario).</summary>
    public abstract void TweakParameter(OhlcvSeries s);
}

public sealed class Sma(int period, string color) : Indicator($"SMA {period}", 0, color)
{
    public int Period { get; private set; } = period;
    public override int WarmUp => Period - 1;

    public override void ComputeAll(OhlcvSeries s)
    {
        int n = s.Count;
        Values.Resize(n);
        var c = s.Close.ReadOnlySpan; var v = Values.Span;
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            sum += c[i];
            if (i >= Period) sum -= c[i - Period];
            v[i] = i >= Period - 1 ? sum / Period : double.NaN;
        }
    }

    public override void UpdateTail(OhlcvSeries s)
    {
        int n = s.Count;
        Values.Resize(n);
        int i = n - 1;
        if (i < Period - 1) { Values[i] = double.NaN; return; }
        var c = s.Close.ReadOnlySpan;
        double sum = 0;
        for (int k = i - Period + 1; k <= i; k++) sum += c[k];
        Values[i] = sum / Period;
    }

    public override void TweakParameter(OhlcvSeries s)
    {
        Period = Period % 2 == 0 ? Period + 1 : Period - 1;
        Name = $"SMA {Period}";
        ComputeAll(s);
    }
}

public sealed class Rsi(int period, string color) : Indicator($"RSI {period}", 1, color)
{
    public int Period { get; private set; } = period;
    readonly NumBuffer<double> _avgGain = new(1024), _avgLoss = new(1024);
    public override int WarmUp => Period;

    public override void ComputeAll(OhlcvSeries s)
    {
        int n = s.Count;
        Values.Resize(n); _avgGain.Resize(n); _avgLoss.Resize(n);
        for (int i = 0; i < n; i++) Compute(s, i);
    }

    void Compute(OhlcvSeries s, int i)
    {
        var c = s.Close.RawArray;
        if (i == 0) { _avgGain[0] = 0; _avgLoss[0] = 0; Values[0] = double.NaN; return; }
        double ch = c[i] - c[i - 1];
        double g = ch > 0 ? ch : 0, l = ch < 0 ? -ch : 0;
        double ag, al;
        if (i <= Period)
        {
            // simple average seed
            ag = (_avgGain[i - 1] * (i - 1) + g) / i;
            al = (_avgLoss[i - 1] * (i - 1) + l) / i;
        }
        else
        {
            ag = (_avgGain[i - 1] * (Period - 1) + g) / Period;
            al = (_avgLoss[i - 1] * (Period - 1) + l) / Period;
        }
        _avgGain[i] = ag; _avgLoss[i] = al;
        Values[i] = i < Period ? double.NaN : al == 0 ? 100 : 100 - 100 / (1 + ag / al);
    }

    public override void UpdateTail(OhlcvSeries s)
    {
        int n = s.Count;
        Values.Resize(n); _avgGain.Resize(n); _avgLoss.Resize(n);
        Compute(s, n - 1);
    }

    public override void TweakParameter(OhlcvSeries s)
    {
        Period = Period == 14 ? 15 : 14;
        Name = $"RSI {Period}";
        ComputeAll(s);
    }
}
