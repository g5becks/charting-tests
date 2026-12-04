using ChartEval.Engine;
namespace Sts.Core;

public enum OutputKind { Line, Histogram, Area, Band }

/// <summary>One externally computed output column (or two for a band) aligned 1:1 with bars. NaN = no value (gap).</summary>
public sealed class StudyOutput(string id, string name, OutputKind kind, string pane, string color)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public OutputKind Kind { get; } = kind;
    public string Pane { get; } = pane;
    public string Color { get; } = color;
    public string? Color2 { get; init; }
    public int Width { get; init; } = 1;
    public bool ColorBySign { get; init; }
    public string Style { get; init; } = "solid";
    public NumBuffer<double> A { get; } = new(1024);
    public NumBuffer<double>? B { get; } = kind == OutputKind.Band ? new(1024) : null;
    public int Columns => Kind == OutputKind.Band ? 2 : 1;
    public void Resize(int n) { A.Resize(n); B?.Resize(n); }
}

/// <summary>Stand-in for an F# indicator-engine study: arbitrary outputs + annotations it owns.</summary>
public abstract class Study
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public abstract string Type { get; }
    public abstract string Title { get; }
    public List<StudyOutput> Outputs { get; } = new();
    public List<(string pane, double value, string color)> Levels { get; } = new();
    public bool Visible { get; set; } = true;
    /// <summary>Identity of the computation (type + parameters): equal keys on the same series can share one instance.</summary>
    public virtual string Key => Type + "|" + Title + "|" + string.Join(",", Outputs.Select(o => o.Color));
    public abstract void ComputeAll(OhlcvSeries s, AnnotationSet ann);
    /// <summary>Recompute the last bar's values (forming bar changed or a bar was appended). Must be O(period).</summary>
    public abstract void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended);
    /// <summary>Parameter change: full recompute (exercises "historical outputs modified").</summary>
    public virtual void Tweak(OhlcvSeries s, AnnotationSet ann) => ComputeAll(s, ann);
    protected string OutId(string k) => Id + ":" + k;
}

public sealed class SmaStudy : Study
{
    public int Period { get; private set; }
    readonly bool _ema;
    public override string Type => _ema ? "EMA" : "SMA";
    public override string Title => Type + " " + Period;
    public SmaStudy(int period, string color, bool ema = false, int width = 1)
    { Period = period; _ema = ema; Outputs.Add(new StudyOutput(OutId("v"), Title, OutputKind.Line, "price", color) { Width = width }); }
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { var o = Outputs[0]; o.Resize(s.Count); for (int i = 0; i < s.Count; i++) Calc(s, i); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { Outputs[0].Resize(s.Count); Calc(s, s.Count - 1); }
    public override void Tweak(OhlcvSeries s, AnnotationSet ann) { Period += Period % 2 == 0 ? 1 : -1; ComputeAll(s, ann); }
    void Calc(OhlcvSeries s, int i)
    {
        var v = Outputs[0].A; var c = s.Close.RawArray;
        if (i < Period - 1) { v[i] = double.NaN; return; }
        if (_ema)
        {
            double k = 2.0 / (Period + 1);
            if (i == Period - 1) { double sum = 0; for (int j = 0; j < Period; j++) sum += c[j]; v[i] = sum / Period; }
            else v[i] = c[i] * k + v[i - 1] * (1 - k);
        }
        else { double sum = 0; for (int j = i - Period + 1; j <= i; j++) sum += c[j]; v[i] = sum / Period; }
    }
}

public sealed class BollingerStudy : Study
{
    readonly int _p; readonly double _k;
    public override string Type => "BB";
    public override string Title => "BB " + _p + " " + _k;
    public BollingerStudy(int p = 20, double k = 2)
    {
        _p = p; _k = k;
        Outputs.Add(new StudyOutput(OutId("band"), "BB band", OutputKind.Band, "price", "#2962ff") { Color2 = "rgba(41,98,255,0.08)" });
        Outputs.Add(new StudyOutput(OutId("mid"), "BB basis", OutputKind.Line, "price", "#ff6d00"));
    }
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { foreach (var o in Outputs) o.Resize(s.Count); for (int i = 0; i < s.Count; i++) Calc(s, i); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { foreach (var o in Outputs) o.Resize(s.Count); Calc(s, s.Count - 1); }
    void Calc(OhlcvSeries s, int i)
    {
        var band = Outputs[0]; var mid = Outputs[1].A; var c = s.Close.RawArray;
        if (i < _p - 1) { band.A[i] = band.B![i] = mid[i] = double.NaN; return; }
        double sum = 0, sq = 0; for (int j = i - _p + 1; j <= i; j++) { sum += c[j]; sq += c[j] * c[j]; }
        double m = sum / _p, sd = Math.Sqrt(Math.Max(0, sq / _p - m * m));
        mid[i] = m; band.A[i] = m + _k * sd; band.B![i] = m - _k * sd;
    }
}

/// <summary>Session VWAP: resets at each session open and is undefined (NaN) on the first bar -> discontinuous series.</summary>
public sealed class VwapStudy : Study
{
    public override string Type => "VWAP";
    public override string Title => "VWAP (session)";
    double _pv, _vv, _pvPrev, _vvPrev; int _last = -1;
    public VwapStudy() => Outputs.Add(new StudyOutput(OutId("v"), "VWAP", OutputKind.Line, "price", "#e91e63") { Width = 2 });
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { Outputs[0].Resize(s.Count); _last = -1; for (int i = 0; i < s.Count; i++) Calc(s, i); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { Outputs[0].Resize(s.Count); Calc(s, s.Count - 1); }
    void Calc(OhlcvSeries s, int i)
    {
        var v = Outputs[0].A;
        if (i != _last) { _pvPrev = _pv; _vvPrev = _vv; _last = i; }
        double tp = (s.High[i] + s.Low[i] + s.Close[i]) / 3, vol = s.Volume[i];
        if (Tf.IsSessionStart(s.Time[i]) || i == 0) { _pv = tp * vol; _vv = vol; v[i] = double.NaN; return; }
        _pv = _pvPrev + tp * vol; _vv = _vvPrev + vol; v[i] = _pv / _vv;
    }
}

public sealed class RsiStudy : Study
{
    public int Period { get; private set; }
    readonly NumBuffer<double> _g = new(1024), _l = new(1024);
    public override string Type => "RSI";
    public override string Title => "RSI " + Period;
    public StudyOutput Out => Outputs[0];
    public RsiStudy(int period = 14, string pane = "RSI", string color = "#7e57c2")
    {
        Period = period;
        Outputs.Add(new StudyOutput(OutId("v"), Title, OutputKind.Line, pane, color) { Width = 2 });
        Levels.Add((pane, 70, "#9e9e9e")); Levels.Add((pane, 30, "#9e9e9e"));
    }
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { Resize(s.Count); for (int i = 0; i < s.Count; i++) Calc(s, i); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { Resize(s.Count); Calc(s, s.Count - 1); }
    public override void Tweak(OhlcvSeries s, AnnotationSet ann) { Period = Period == 14 ? 15 : 14; ComputeAll(s, ann); }
    void Resize(int n) { Out.Resize(n); _g.Resize(n); _l.Resize(n); }
    void Calc(OhlcvSeries s, int i)
    {
        var c = s.Close.RawArray; var v = Out.A;
        if (i == 0) { _g[0] = _l[0] = 0; v[0] = double.NaN; return; }
        double ch = c[i] - c[i - 1], g = ch > 0 ? ch : 0, l = ch < 0 ? -ch : 0;
        int p = Math.Min(i, Period);
        double ag = (_g[i - 1] * (p - 1) + g) / p, al = (_l[i - 1] * (p - 1) + l) / p;
        _g[i] = ag; _l[i] = al;
        v[i] = i < Period ? double.NaN : al == 0 ? 100 : 100 - 100 / (1 + ag / al);
    }
}

public sealed class MacdStudy : Study
{
    readonly int _f, _s, _sig;
    public override string Type => "MACD";
    public override string Title => "MACD " + _f + " " + _s + " " + _sig;
    readonly NumBuffer<double> _ef = new(1024), _es = new(1024);
    public MacdStudy(int f = 12, int s = 26, int sig = 9)
    {
        _f = f; _s = s; _sig = sig;
        Outputs.Add(new StudyOutput(OutId("hist"), "Histogram", OutputKind.Histogram, "MACD", "#26a69a") { Color2 = "#ef5350", ColorBySign = true });
        Outputs.Add(new StudyOutput(OutId("macd"), "MACD", OutputKind.Line, "MACD", "#2962ff"));
        Outputs.Add(new StudyOutput(OutId("sig"), "Signal", OutputKind.Line, "MACD", "#ff6d00"));
    }
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { Resize(s.Count); for (int i = 0; i < s.Count; i++) Calc(s, i); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { Resize(s.Count); Calc(s, s.Count - 1); }
    void Resize(int n) { foreach (var o in Outputs) o.Resize(n); _ef.Resize(n); _es.Resize(n); }
    static double Ema(double prev, double x, int p) => double.IsNaN(prev) ? x : x * (2.0 / (p + 1)) + prev * (1 - 2.0 / (p + 1));
    void Calc(OhlcvSeries s, int i)
    {
        double c = s.Close[i];
        _ef[i] = i == 0 ? c : Ema(_ef[i - 1], c, _f); _es[i] = i == 0 ? c : Ema(_es[i - 1], c, _s);
        var macd = Outputs[1].A; var sig = Outputs[2].A; var h = Outputs[0].A;
        if (i < _s) { macd[i] = sig[i] = h[i] = double.NaN; return; }
        macd[i] = _ef[i] - _es[i];
        sig[i] = double.IsNaN(sig[i - 1]) ? macd[i] : Ema(sig[i - 1], macd[i], _sig);
        h[i] = macd[i] - sig[i];
    }
}

/// <summary>Area oscillator (rate of change) in its own pane.</summary>
public sealed class RocAreaStudy : Study
{
    readonly int _p;
    public override string Type => "ROC";
    public override string Title => "ROC " + _p;
    public RocAreaStudy(int p = 12) { _p = p; Outputs.Add(new StudyOutput(OutId("v"), Title, OutputKind.Area, "ROC", "#00897b") { Color2 = "rgba(0,137,123,0.25)" }); }
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { Outputs[0].Resize(s.Count); for (int i = 0; i < s.Count; i++) Calc(s, i); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { Outputs[0].Resize(s.Count); Calc(s, s.Count - 1); }
    void Calc(OhlcvSeries s, int i) => Outputs[0].A[i] = i < _p ? double.NaN : 100 * (s.Close[i] / s.Close[i - _p] - 1);
}

/// <summary>SMA crossover signals -> buy/sell markers. The forming bar can create/remove a provisional marker (conditional drawing).</summary>
public sealed class CrossSignalStudy(int fast = 10, int slow = 30, int span = 3000) : Study
{
    public override string Type => "Signals";
    public override string Title => "Cross " + fast + "/" + slow;
    static double Sma(OhlcvSeries s, int i, int p) { if (i < p - 1) return double.NaN; double sum = 0; for (int j = i - p + 1; j <= i; j++) sum += s.Close[j]; return sum / p; }
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann)
    {
        ann.RemoveOwner(Id);
        for (int i = Math.Max(slow + 1, s.Count - span); i < s.Count; i++) Eval(s, ann, i);
    }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) => Eval(s, ann, s.Count - 1);
    void Eval(OhlcvSeries s, AnnotationSet ann, int i)
    {
        if (i < slow + 1) return;
        double f0 = Sma(s, i - 1, fast), s0 = Sma(s, i - 1, slow), f1 = Sma(s, i, fast), s1 = Sma(s, i, slow);
        string id = Id + ":" + s.Time[i];
        bool up = f0 <= s0 && f1 > s1, dn = f0 >= s0 && f1 < s1;
        if (up) ann.Upsert(new Annotation(id, AnnKind.Marker, "price", s.Time[i], s.Low[i], 0, 0, "#26a69a", "Buy", Shape: "arrowUp", Owner: Id, I1: i));
        else if (dn) ann.Upsert(new Annotation(id, AnnKind.Marker, "price", s.Time[i], s.High[i], 0, 0, "#ef5350", "Sell", Shape: "arrowDown", Owner: Id, I1: i));
        else ann.Remove(id);
    }
}

/// <summary>RSI divergence with a realistic lifecycle: a provisional (dashed) divergence is created while the forming pivot
/// develops, moved as new lows/highs print, finalized (solid + label) once the pivot is confirmed, or removed if invalidated.</summary>
public sealed class DivergenceStudy(RsiStudy rsi, int lookback = 5, int maxGap = 80, int span = 4000) : Study
{
    public override string Type => "Divergence";
    public override string Title => "RSI divergence";
    public RsiStudy Rsi => rsi;
    readonly List<int> _lows = new(), _highs = new();
    int _scanned;
    public long Created, Moved, Finalized, Removed;

    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann)
    {
        ann.RemoveOwner(Id); _lows.Clear(); _highs.Clear();
        _scanned = Math.Max(lookback + rsi.Period, s.Count - span);
        Scan(s, ann, s.Count);
        Provisional(s, ann);
    }

    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended)
    {
        if (appended) Scan(s, ann, s.Count);
        Provisional(s, ann);
    }

    bool IsPivot(OhlcvSeries s, int i, bool low)
    {
        for (int k = i - lookback; k <= i + lookback; k++)
        {
            if (k == i || k < 0 || k >= s.Count) continue;
            if (low ? s.Low[k] <= s.Low[i] : s.High[k] >= s.High[i]) return false;
        }
        return true;
    }

    void Scan(OhlcvSeries s, AnnotationSet ann, int n)
    {
        var r = rsi.Out.A;
        for (; _scanned < n - lookback; _scanned++)
        {
            int i = _scanned;
            if (IsPivot(s, i, true)) { TryFinal(s, ann, _lows, i, true, r); _lows.Add(i); }
            if (IsPivot(s, i, false)) { TryFinal(s, ann, _highs, i, false, r); _highs.Add(i); }
        }
    }

    void TryFinal(OhlcvSeries s, AnnotationSet ann, List<int> piv, int b, bool bull, NumBuffer<double> r)
    {
        string pid = Id + ":prov:" + (bull ? "L" : "H");
        bool hadProv = ann.Get(pid + ":p") is not null;
        if (hadProv) { ann.Remove(pid + ":p"); ann.Remove(pid + ":r"); }
        if (piv.Count == 0) return;
        int a = piv[^1];
        if (b - a > maxGap) return;
        bool div = bull ? s.Low[b] < s.Low[a] && r[b] > r[a] : s.High[b] > s.High[a] && r[b] < r[a];
        if (!div) { if (hadProv) Removed++; return; }
        Emit(s, ann, Id + ":" + s.Time[b], a, b, bull, "solid", r, true);
        Finalized++;
    }

    void Emit(OhlcvSeries s, AnnotationSet ann, string id, int a, int b, bool bull, string style, NumBuffer<double> r, bool label)
    {
        string col = bull ? "#26a69a" : "#ef5350";
        double pa = bull ? s.Low[a] : s.High[a], pb = bull ? s.Low[b] : s.High[b];
        ann.Upsert(new Annotation(id + ":p", AnnKind.TrendLine, "price", s.Time[a], pa, s.Time[b], pb, col, Style: style, Owner: Id, I1: a, I2: b));
        ann.Upsert(new Annotation(id + ":r", AnnKind.TrendLine, rsi.Out.Pane, s.Time[a], r[a], s.Time[b], r[b], col, Style: style, Owner: Id, I1: a, I2: b));
        if (label) ann.Upsert(new Annotation(id + ":l", AnnKind.Label, "price", s.Time[b], pb, 0, 0, col, bull ? "Bull div" : "Bear div", Owner: Id, I1: b));
    }

    // The developing extreme of the last few (unconfirmed) bars forms a provisional divergence.
    void Provisional(OhlcvSeries s, AnnotationSet ann)
    {
        var r = rsi.Out.A; int n = s.Count;
        foreach (bool bull in new[] { true, false })
        {
            string pid = Id + ":prov:" + (bull ? "L" : "H");
            var piv = bull ? _lows : _highs;
            int b = -1;
            for (int i = Math.Max(0, n - lookback); i < n; i++)
                if (b < 0 || (bull ? s.Low[i] < s.Low[b] : s.High[i] > s.High[b])) b = i;
            bool ok = b > 0 && piv.Count > 0 && b - piv[^1] <= maxGap && b - piv[^1] > lookback && !double.IsNaN(r[b]);
            if (ok)
            {
                int a = piv[^1];
                for (int k = Math.Max(0, b - lookback); k < b && ok; k++) if (bull ? s.Low[k] <= s.Low[b] : s.High[k] >= s.High[b]) ok = false;
                ok = ok && (bull ? s.Low[b] < s.Low[a] && r[b] > r[a] : s.High[b] > s.High[a] && r[b] < r[a]);
                if (ok)
                {
                    var prev = ann.Get(pid + ":p");
                    if (prev is null) Created++; else if (prev.T2 != s.Time[b] || prev.P2 != (bull ? s.Low[b] : s.High[b])) Moved++;
                    Emit(s, ann, pid, a, b, bull, "dashed", r, false);
                    continue;
                }
            }
            if (ann.Get(pid + ":p") is not null) { ann.Remove(pid + ":p"); ann.Remove(pid + ":r"); Removed++; }
        }
    }
}

/// <summary>Key levels: horizontal price levels, rectangular zones, vertical session markers, labels and custom symbols.</summary>
public sealed class KeyLevelsStudy(int span = 600) : Study
{
    public override string Type => "Levels";
    public override string Title => "Key levels & zones";
    int _lastAt = -1000;
    public override void ComputeAll(OhlcvSeries s, AnnotationSet ann) { _lastAt = -1000; Build(s, ann); }
    public override void UpdateTail(OhlcvSeries s, AnnotationSet ann, bool appended) { if (appended && s.Count - _lastAt >= 50) Build(s, ann); }
    void Build(OhlcvSeries s, AnnotationSet ann)
    {
        _lastAt = s.Count;
        ann.RemoveOwner(Id);
        int n = s.Count, a = Math.Max(0, n - span);
        int hi = a, lo = a;
        for (int i = a; i < n; i++) { if (s.High[i] > s.High[hi]) hi = i; if (s.Low[i] < s.Low[lo]) lo = i; }
        double range = s.High[hi] - s.Low[lo];
        ann.Upsert(new Annotation(Id + ":res", AnnKind.HLine, "price", s.Time[hi], s.High[hi], 0, 0, "#ef5350", "Resistance", "dashed", Owner: Id, I1: hi));
        ann.Upsert(new Annotation(Id + ":sup", AnnKind.HLine, "price", s.Time[lo], s.Low[lo], 0, 0, "#26a69a", "Support", "dashed", Owner: Id, I1: lo));
        int z1 = Math.Max(a, n - span / 2), z2 = n - 1;
        ann.Upsert(new Annotation(Id + ":zone1", AnnKind.Rect, "price", s.Time[a], s.Low[lo] + range * 0.08, s.Time[z1], s.Low[lo], "rgba(38,166,154,0.18)", "Demand", Owner: Id, I1: a, I2: z1));
        ann.Upsert(new Annotation(Id + ":zone2", AnnKind.Rect, "price", s.Time[z1], s.High[hi], s.Time[z2], s.High[hi] - range * 0.08, "rgba(239,83,80,0.15)", "Supply", Owner: Id, I1: z1, I2: z2));
        ann.Upsert(new Annotation(Id + ":hiSym", AnnKind.Marker, "price", s.Time[hi], s.High[hi], 0, 0, "#ffb300", "High", Shape: "diamond", Owner: Id, I1: hi));
        ann.Upsert(new Annotation(Id + ":note", AnnKind.Label, "price", s.Time[lo], s.Low[lo], 0, 0, "#607d8b", "Range low", Owner: Id, I1: lo));
        int vl = 0;
        for (int i = n - 1; i >= a && vl < 6; i--)
            if (Tf.IsSessionStart(s.Time[i]) && DateTimeOffset.FromUnixTimeSeconds(s.Time[i]).DayOfWeek == DayOfWeek.Monday)
                ann.Upsert(new Annotation(Id + ":wk" + vl++, AnnKind.VLine, "price", s.Time[i], 0, 0, 0, "rgba(120,144,156,0.6)", "Week", "dotted", Owner: Id, I1: i));
    }
}

public static class StudyCatalog
{
    static readonly string[] Pal = ["#2962ff", "#ff6d00", "#00bfa5", "#d500f9", "#ffd600", "#6d4c41", "#00b8d4", "#c51162", "#64dd17", "#304ffe"];

    /// <summary>Benchmark mixes: overlays and oscillator panes, identical for every library.</summary>
    public static List<Study> BenchSet(int count)
    {
        if (count <= 1) return [new SmaStudy(20, "#2962ff")];
        var rsi = new RsiStudy();
        if (count == 4) return [new SmaStudy(20, "#2962ff"), new SmaStudy(50, "#ff6d00"), new BollingerStudy(), rsi];
        Study[] baseSet = [new SmaStudy(20, "#2962ff"), new SmaStudy(50, "#ff6d00"), new BollingerStudy(), rsi,
            new MacdStudy(), new VwapStudy(), new SmaStudy(9, "#00bfa5", ema: true), new SmaStudy(21, "#d500f9", ema: true), new RocAreaStudy(), new SmaStudy(100, "#6d4c41")];
        var l = baseSet.Take(Math.Min(count, 10)).ToList();
        for (int k = 10; k < count; k++)
            l.Add(k % 5 == 4 ? new RsiStudy(7 + k, "RSI2", Pal[k % Pal.Length]) : new SmaStudy(5 + k * 7, Pal[k % Pal.Length], ema: k % 2 == 0));
        return l;
    }

    public static List<Study> Workspace()
    {
        var rsi = new RsiStudy();
        return [new SmaStudy(20, "#2962ff"), new SmaStudy(50, "#ff6d00"), new BollingerStudy(), new VwapStudy(), rsi, new DivergenceStudy(rsi),
            new MacdStudy(), new CrossSignalStudy(), new KeyLevelsStudy()];
    }

    public static readonly (string type, string title)[] Addable = [("SMA", "Simple MA"), ("EMA", "Exponential MA"), ("BB", "Bollinger Bands"), ("VWAP", "Session VWAP"),
        ("RSI", "RSI + divergence"), ("MACD", "MACD"), ("ROC", "Rate of change (area)"), ("Signals", "MA cross signals"), ("Levels", "Key levels & zones")];

    public static List<Study> Create(string type, int period = 0)
    {
        switch (type)
        {
            case "SMA": return [new SmaStudy(period > 0 ? period : 30, "#00b8d4")];
            case "EMA": return [new SmaStudy(period > 0 ? period : 13, "#c51162", ema: true)];
            case "BB": return [new BollingerStudy(period > 0 ? period : 20)];
            case "VWAP": return [new VwapStudy()];
            case "RSI": { var r = new RsiStudy(period > 0 ? period : 14); return [r, new DivergenceStudy(r)]; }
            case "MACD": return [new MacdStudy()];
            case "ROC": return [new RocAreaStudy(period > 0 ? period : 12)];
            case "Signals": return [new CrossSignalStudy()];
            default: return [new KeyLevelsStudy()];
        }
    }
}
