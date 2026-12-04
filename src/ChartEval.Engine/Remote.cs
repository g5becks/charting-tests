namespace ChartEval.Engine;

/// <summary>Indicator whose values are computed elsewhere (server) and only displayed by this client.</summary>
public sealed class ExternalIndicator(string name, int pane, string color, int warmUp) : Indicator(name, pane, color)
{
    public override int WarmUp => warmUp;
    public override void ComputeAll(OhlcvSeries s) { }
    public override void UpdateTail(OhlcvSeries s) { if (Values.Count < s.Count) Values.Resize(s.Count); }
    public override void TweakParameter(OhlcvSeries s) { }
}

/// <summary>Wire format for history (columnar float64, little-endian) and ticks. Only market data + indicator values travel.</summary>
public static class Wire
{
    public static byte[] EncodeHistory(ChartModel m)
    {
        int n = m.Bars.Count, k = m.Indicators.Count;
        var buf = new byte[8 + n * 8 * (6 + k)];
        BitConverter.TryWriteBytes(buf.AsSpan(0, 4), n); BitConverter.TryWriteBytes(buf.AsSpan(4, 4), k);
        int off = 8;
        void Col(ReadOnlySpan<double> s) { System.Runtime.InteropServices.MemoryMarshal.AsBytes(s).CopyTo(buf.AsSpan(off)); off += s.Length * 8; }
        var t = new double[n]; for (int i = 0; i < n; i++) t[i] = m.Bars.Time[i];
        Col(t); Col(m.Bars.Open.ReadOnlySpan); Col(m.Bars.High.ReadOnlySpan); Col(m.Bars.Low.ReadOnlySpan); Col(m.Bars.Close.ReadOnlySpan); Col(m.Bars.Volume.ReadOnlySpan);
        foreach (var ind in m.Indicators) Col(ind.Values.ReadOnlySpan);
        return buf;
    }

    public static ChartModel DecodeHistory(byte[] buf, IReadOnlyList<(string name, int pane, string color, int warmUp)> meta)
    {
        int n = BitConverter.ToInt32(buf, 0), k = BitConverter.ToInt32(buf, 4);
        var cols = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, double>(buf.AsSpan(8));
        var s = new OhlcvSeries(n + 8192);
        for (int i = 0; i < n; i++) s.Add((long)cols[i], cols[n + i], cols[2 * n + i], cols[3 * n + i], cols[4 * n + i], cols[5 * n + i]);
        var inds = new List<Indicator>();
        for (int j = 0; j < k; j++)
        {
            var (name, pane, color, warm) = j < meta.Count ? meta[j] : ($"ind{j}", 0, "#888888", 0);
            var ind = new ExternalIndicator(name, pane, color, warm);
            ind.Values.Resize(n); cols.Slice((6 + j) * n, n).CopyTo(ind.Values.Span);
            inds.Add(ind);
        }
        return ChartModel.FromParts(s, inds);
    }
}

/// <summary>One market-data update pushed by the server: the forming bar plus each indicator's latest value.</summary>
public sealed record Tick(string Symbol, long Time, double Open, double High, double Low, double Close, double Volume, double[] Indicators, bool Appended, double SentEpochMs);
