using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ChartEval.Engine;
namespace Sts.Core;

public enum FrameKind { Load = 1, Prepend = 2, Tail = 3, AppendAfter = 4, ReplaceCols = 5 }

public sealed class FeedStats
{
    public long TicksGenerated, TicksApplied, FramesSent, TailFrames, CoalescedTicks, BytesEncoded, EncodeTicks, EncodeAllocBytes, HistoryRequests;
    public double EncodeMsTotal;
}

/// <summary>Server-side state of one chart: full history + studies + annotations in .NET; only a bounded window is mirrored
/// to the JS renderer as columnar float64 frames. One instance per chart component; not thread-safe (driven from the
/// component's dispatcher).</summary>
public sealed class ChartFeed
{
    public const int HeaderBytes = 64, Magic = 0x31535453;
    public string Symbol { get; private set; } = "AAPL";
    public Timeframe Timeframe { get; private set; } = Timeframe.M5;
    public OhlcvSeries Bars { get; private set; } = new(16);
    public List<Study> Studies { get; } = new();
    public AnnotationSet Ann { get; private set; } = new();
    public int WindowSize { get; set; }           // 0 = mirror the full history
    public int Lo { get; private set; }
    public int Hi { get; private set; }
    public bool Live => _live;
    bool _live = true;
    public int TicksPerBar { get; set; } = 20;
    public FeedStats Stats { get; } = new();
    public int Seq { get; private set; }
    Rng _rng = new(7); double _vol = 0.002; int _tickInBar;
    int _dirtyFrom = int.MaxValue; int _pendingTicks; double _oldestStamp;
    readonly List<string> _colIds = new();   // column order beyond OHLCV, shared with JS

    public IEnumerable<StudyOutput> Outputs => Studies.SelectMany(s => s.Outputs);
    public int ColumnCount => 6 + Outputs.Sum(o => o.Columns);

    public void Load(string symbol, Timeframe tf, int bars, IEnumerable<Study>? studies = null)
    {
        Symbol = symbol; Timeframe = tf;
        Bars = MarketData.Generate(symbol, tf, bars);
        _rng = new Rng(MarketData.Seed(symbol, tf) ^ 0xABCDEF);
        _vol = tf == Timeframe.D1 ? 0.012 : tf == Timeframe.H1 ? 0.004 : 0.002;
        _tickInBar = 0;
        if (studies is not null) { Studies.Clear(); Studies.AddRange(studies); }
        Ann = new AnnotationSet();
        foreach (var s in Studies) s.ComputeAll(Bars, Ann);
        Ann.ClearPending();
        Hi = Bars.Count; Lo = WindowSize > 0 ? Math.Max(0, Hi - WindowSize) : 0; _live = true;
        _dirtyFrom = int.MaxValue; _pendingTicks = 0;
    }

    // ---------- streaming ----------
    /// <summary>One market-data update (the forming bar changes; every TicksPerBar-th tick opens a new bar).</summary>
    public bool Tick(double stampMs)
    {
        Stats.TicksGenerated++;
        var b = Bars; bool appended = false;
        if (++_tickInBar >= TicksPerBar)
        {
            _tickInBar = 0;
            var (o, h, l, c, v) = MarketData.NextBar(_rng, b.Close[b.Count - 1], _vol);
            b.Add(Tf.Next(b.Time[b.Count - 1], Timeframe), o, Math.Max(o, c), Math.Min(o, c), o, v * 0.05);
            appended = true;
        }
        else
        {
            int i = b.Count - 1;
            double c = b.Close[i] * (1 + _rng.NextGaussian() * _vol * 0.15);
            b.Close[i] = c; if (c > b.High[i]) b.High[i] = c; if (c < b.Low[i]) b.Low[i] = c;
            b.Volume[i] += _rng.NextDouble() * 60;
        }
        foreach (var s in Studies) s.UpdateTail(b, Ann, appended);
        Stats.TicksApplied++;
        if (_live)
        {
            int from = appended ? b.Count - 2 : b.Count - 1;
            if (from < _dirtyFrom) _dirtyFrom = from;
            if (_pendingTicks++ == 0) _oldestStamp = stampMs;
        }
        return appended;
    }

    public bool HasPendingTail => _pendingTicks > 0;

    /// <summary>Coalesced tail frame: every bar touched since the last frame (so no update is lost), or null.</summary>
    public byte[]? TakeTail()
    {
        if (_pendingTicks == 0) return null;
        int from = Math.Max(Lo, Math.Min(_dirtyFrom, Bars.Count - 1));
        var f = Encode(FrameKind.Tail, from, Bars.Count, ticks: _pendingTicks, stamp: _oldestStamp);
        Stats.TailFrames++; Stats.CoalescedTicks += _pendingTicks - 1;
        Hi = Bars.Count; _dirtyFrom = int.MaxValue; _pendingTicks = 0;
        return f;
    }

    // ---------- windowing ----------
    public byte[] LoadFrame() => Encode(FrameKind.Load, Lo, Hi);

    /// <summary>Older history before the window. Evicts the newest bars when the window would exceed its bound
    /// (never closer than keepAtLeastTo, the last visible bar + margin, supplied by the renderer).</summary>
    public byte[] LoadBefore(int count, int visibleTo)
    {
        Stats.HistoryRequests++;
        int newLo = Math.Max(0, Lo - count);
        int keepHi = Hi;
        if (WindowSize > 0 && keepHi - newLo > WindowSize) keepHi = (int)Math.Max(Math.Min(Bars.Count, (long)visibleTo + count / 2), newLo + WindowSize);
        if (keepHi > Hi) keepHi = Hi;
        var f = Encode(FrameKind.Prepend, newLo, Lo, keepLo: newLo, keepHi: keepHi);
        Lo = newLo;
        if (keepHi < Hi) { Hi = keepHi; _live = false; _dirtyFrom = int.MaxValue; _pendingTicks = 0; }
        return f;
    }

    public byte[] LoadAfter(int count, int visibleFrom)
    {
        Stats.HistoryRequests++;
        int newHi = Math.Min(Bars.Count, Hi + count);
        int keepLo = Lo;
        if (WindowSize > 0 && newHi - keepLo > WindowSize) keepLo = Math.Min(Math.Max(0, visibleFrom - count / 2), newHi - WindowSize);
        if (keepLo < Lo) keepLo = Lo;
        var f = Encode(FrameKind.AppendAfter, Hi, newHi, keepLo: keepLo, keepHi: newHi);
        Hi = newHi; Lo = keepLo;
        if (Hi >= Bars.Count) { _live = true; _dirtyFrom = int.MaxValue; _pendingTicks = 0; }
        return f;
    }

    /// <summary>Re-center the window on a timestamp (navigate to date) or on the latest bar (t = null).</summary>
    public byte[] Recenter(long? t)
    {
        int span = WindowSize > 0 ? WindowSize : Bars.Count;
        if (t is null) { Hi = Bars.Count; Lo = Math.Max(0, Hi - span); _live = true; }
        else
        {
            int i = Bars.IndexOf(t.Value);
            Lo = Math.Max(0, i - span / 2); Hi = Math.Min(Bars.Count, Lo + span); Lo = Math.Max(0, Hi - span);
            _live = Hi >= Bars.Count;
        }
        _dirtyFrom = int.MaxValue; _pendingTicks = 0;
        return LoadFrame();
    }

    // ---------- studies ----------
    public (Study[] added, byte[] frame) AddStudies(IEnumerable<Study> studies)
    {
        var list = studies.ToArray();
        int colOffset = ColumnCount;
        foreach (var s in list) { s.ComputeAll(Bars, Ann); Studies.Add(s); }
        return (list, EncodeColumns(list.SelectMany(s => s.Outputs), colOffset));
    }

    public void RemoveStudy(string id)
    {
        var s = Studies.FirstOrDefault(x => x.Id == id); if (s is null) return;
        Studies.Remove(s); Ann.RemoveOwner(s.Id);
        foreach (var d in Studies.OfType<DivergenceStudy>().Where(d => d.Rsi == s).ToList()) { Studies.Remove(d); Ann.RemoveOwner(d.Id); }
    }

    /// <summary>Parameter change that rewrites historical outputs: re-sends only that study's columns for the window.</summary>
    public byte[] TweakStudy(string id)
    {
        var s = Studies.First(x => x.Id == id);
        s.Tweak(Bars, Ann);
        return EncodeColumns(s.Outputs, ColumnOffsetOf(s));
    }

    public int ColumnOffsetOf(Study target)
    {
        int c = 6;
        foreach (var s in Studies) { if (s == target) return c; c += s.Outputs.Sum(o => o.Columns); }
        throw new ArgumentException("unknown study");
    }

    byte[] EncodeColumns(IEnumerable<StudyOutput> outs, int colOffset)
    {
        var cols = new List<double[]>();
        foreach (var o in outs) { cols.Add(o.A.RawArray); if (o.B is not null) cols.Add(o.B.RawArray); }
        return EncodeRaw(FrameKind.ReplaceCols, Lo, Hi, cols, colOffset, 0, 0, -1, -1);
    }

    // ---------- encoding ----------
    public byte[] Encode(FrameKind kind, int lo, int hi, int ticks = 0, double stamp = 0, int keepLo = -1, int keepHi = -1)
    {
        var cols = new List<double[]>(ColumnCount) { Bars.Open.RawArray, Bars.High.RawArray, Bars.Low.RawArray, Bars.Close.RawArray, Bars.Volume.RawArray };
        foreach (var o in Outputs) { cols.Add(o.A.RawArray); if (o.B is not null) cols.Add(o.B.RawArray); }
        return EncodeRaw(kind, lo, hi, cols, 0, ticks, stamp, keepLo, keepHi, withTime: true);
    }

    byte[] EncodeRaw(FrameKind kind, int lo, int hi, List<double[]> cols, int colOffset, int ticks, double stamp, int keepLo, int keepHi, bool withTime = false)
    {
        long a0 = GC.GetAllocatedBytesForCurrentThread(); long t0 = Stopwatch.GetTimestamp();
        int n = Math.Max(0, hi - lo), nc = cols.Count + (withTime ? 1 : 0);
        var buf = GC.AllocateUninitializedArray<byte>(HeaderBytes + n * nc * 8);
        var h = buf.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(h[0..], Magic);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], (int)kind);
        BinaryPrimitives.WriteInt32LittleEndian(h[8..], n);
        BinaryPrimitives.WriteInt32LittleEndian(h[12..], nc);
        BinaryPrimitives.WriteInt32LittleEndian(h[16..], lo);
        BinaryPrimitives.WriteInt32LittleEndian(h[20..], Bars.Count);
        BinaryPrimitives.WriteInt32LittleEndian(h[24..], ++Seq);
        BinaryPrimitives.WriteInt32LittleEndian(h[28..], ticks);
        BinaryPrimitives.WriteInt32LittleEndian(h[32..], keepLo);
        BinaryPrimitives.WriteInt32LittleEndian(h[36..], keepHi);
        BinaryPrimitives.WriteInt32LittleEndian(h[40..], colOffset);
        BinaryPrimitives.WriteDoubleLittleEndian(h[48..], stamp);
        BinaryPrimitives.WriteDoubleLittleEndian(h[56..], NowMs());
        int off = HeaderBytes;
        if (withTime)
        {
            var dst = MemoryMarshal.Cast<byte, double>(h.Slice(off, n * 8)); var t = Bars.Time.RawArray;
            for (int i = 0; i < n; i++) dst[i] = t[lo + i];
            off += n * 8;
        }
        foreach (var c in cols) { MemoryMarshal.AsBytes(c.AsSpan(lo, n)).CopyTo(h.Slice(off)); off += n * 8; }
        Stats.FramesSent++; Stats.BytesEncoded += buf.Length;
        Stats.EncodeTicks += Stopwatch.GetTimestamp() - t0; Stats.EncodeAllocBytes += GC.GetAllocatedBytesForCurrentThread() - a0;
        return buf;
    }

    public static double NowMs() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds; // same clock as JS Date.now()/performance.timeOrigin

    // ---------- JSON (hand-written: trim-safe, no reflection) ----------
    public string SchemaJson()
    {
        using var ms = new MemoryStream(); using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("symbol", Symbol); w.WriteString("tf", Tf.Label(Timeframe)); w.WriteNumber("barSeconds", Tf.Seconds(Timeframe));
            w.WriteNumber("total", Bars.Count); w.WriteNumber("window", WindowSize);
            w.WriteStartArray("studies");
            foreach (var s in Studies) WriteStudy(w, s);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public string StudiesJson(IEnumerable<Study> studies)
    {
        using var ms = new MemoryStream(); using (var w = new Utf8JsonWriter(ms)) { w.WriteStartArray(); foreach (var s in studies) WriteStudy(w, s); w.WriteEndArray(); }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    static void WriteStudy(Utf8JsonWriter w, Study s)
    {
        w.WriteStartObject();
        w.WriteString("id", s.Id); w.WriteString("type", s.Type); w.WriteString("title", s.Title); w.WriteBoolean("visible", s.Visible);
        w.WriteStartArray("outputs");
        foreach (var o in s.Outputs)
        {
            w.WriteStartObject();
            w.WriteString("id", o.Id); w.WriteString("name", o.Name); w.WriteString("kind", o.Kind.ToString().ToLowerInvariant());
            w.WriteString("pane", o.Pane); w.WriteString("color", o.Color); if (o.Color2 is not null) w.WriteString("color2", o.Color2);
            w.WriteNumber("width", o.Width); w.WriteBoolean("colorBySign", o.ColorBySign); w.WriteNumber("cols", o.Columns);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("levels");
        foreach (var (pane, v, c) in s.Levels) { w.WriteStartObject(); w.WriteString("pane", pane); w.WriteNumber("value", v); w.WriteString("color", c); w.WriteEndObject(); }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    public string AnnotationsJson(IEnumerable<AnnChange> changes)
    {
        using var ms = new MemoryStream(); using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            foreach (var ch in changes)
            {
                w.WriteStartObject(); w.WriteString("id", ch.Id);
                if (ch.Item is { } a) WriteAnn(w, a); else w.WriteBoolean("rm", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public string AllAnnotationsJson() => AnnotationsJson(Ann.Items.Select(a => new AnnChange(a.Id, a)));

    void WriteAnn(Utf8JsonWriter w, Annotation a)
    {
        int i1 = a.I1 >= 0 ? a.I1 : Bars.IndexOf(a.T1), i2 = a.Kind is AnnKind.TrendLine or AnnKind.Rect or AnnKind.Fib ? (a.I2 >= 0 ? a.I2 : Bars.IndexOf(a.T2)) : i1;
        w.WriteString("k", a.Kind.ToString()); w.WriteString("pane", a.Pane);
        w.WriteNumber("t1", a.T1); w.WriteNumber("p1", a.P1); w.WriteNumber("t2", a.T2); w.WriteNumber("p2", a.P2);
        w.WriteNumber("i1", i1); w.WriteNumber("i2", i2);
        w.WriteString("c", a.Color); if (a.Text is not null) w.WriteString("txt", a.Text); w.WriteString("st", a.Style);
        if (a.Shape is not null) w.WriteString("sh", a.Shape); w.WriteString("o", a.Owner);
    }

    /// <summary>User drawing from the renderer. Untrusted input: validated and clamped before it touches state.</summary>
    public Annotation? AcceptUserDrawing(string id, string kind, string pane, long t1, double p1, long t2, double p2, string color)
    {
        if (id.Length is 0 or > 64 || !Enum.TryParse<AnnKind>(kind, out var k)) return null;
        if (!double.IsFinite(p1) || !double.IsFinite(p2) || Ann.Count > 5000) return null;
        if (pane.Length > 16 || color.Length > 32) return null;
        if (Ann.Get(id) is { Owner: not "user" }) return null; // engine annotations are read-only for the client
        var a = new Annotation(id, k, pane, t1, p1, t2, p2, color, Owner: "user");
        Ann.Upsert(a); Ann.Drain(); // the client already shows it; do not echo
        return a;
    }

    public void RemoveUserDrawing(string id) { if (Ann.Get(id) is { Owner: "user" }) { Ann.Remove(id); Ann.Drain(); } }

    /// <summary>Order-independent checksum of the mirrored window (and of its last bars) to verify JS state == .NET state.</summary>
    public (double all, double tail) Checksum(int lo, int hi, int tailBars = 50)
    {
        double all = 0, tail = 0;
        var cols = new List<double[]> { Bars.Open.RawArray, Bars.High.RawArray, Bars.Low.RawArray, Bars.Close.RawArray, Bars.Volume.RawArray };
        foreach (var o in Outputs) { cols.Add(o.A.RawArray); if (o.B is not null) cols.Add(o.B.RawArray); }
        for (int i = lo; i < hi; i++)
        {
            double r = Bars.Time[i] * 1e-9;
            for (int c = 0; c < cols.Count; c++) { double v = cols[c][i]; if (double.IsFinite(v)) r += v * (1 + (c % 7) * 0.01); }
            all += r; if (i >= hi - tailBars) tail += r;
        }
        return (all, tail);
    }
}
