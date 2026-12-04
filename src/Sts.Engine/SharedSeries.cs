using ChartEval.Engine;
using Sts.Core;
namespace Sts.Engine;

/// <summary>One symbol/timeframe owned by the engine: history, live bar and shared study outputs. Many charts (circuits,
/// windows) read it; only the engine thread writes it. Readers take the read lock while encoding.</summary>
public sealed class SharedSeries : ISharedSource
{
    public string Symbol { get; }
    public Timeframe Timeframe { get; }
    public OhlcvSeries Bars { get; }
    public AnnotationSet Annotations { get; } = new();   // engine-owned (read-only for clients)
    readonly ReaderWriterLockSlim _lock = new(LockRecursionPolicy.SupportsRecursion);
    readonly Dictionary<string, Study> _studies = new();
    readonly Rng _rng; readonly double _vol; int _tickInBar;
    public int TicksPerBar { get; set; } = 20;
    public long Version { get; private set; }
    int _subscribers;
    public int Subscribers => Volatile.Read(ref _subscribers);
    public int StudyCount { get { using (Read()) return _studies.Count; } }
    event Action<int, bool, double>? Changed;

    public SharedSeries(string symbol, Timeframe tf, int history)
    {
        Symbol = symbol; Timeframe = tf;
        Bars = MarketData.Generate(symbol, tf, history);
        _rng = new Rng(MarketData.Seed(symbol, tf) ^ 0xABCDEF);
        _vol = tf == Timeframe.D1 ? 0.012 : tf == Timeframe.H1 ? 0.004 : 0.002;
    }

    public LockScope Read() { _lock.EnterReadLock(); return new LockScope(_lock, false); }
    IDisposable ISharedSource.ReadLock() => Read();
    LockScope Write() { _lock.EnterWriteLock(); return new LockScope(_lock, true); }
    public sealed class LockScope(ReaderWriterLockSlim l, bool write) : IDisposable
    { public void Dispose() { if (write) l.ExitWriteLock(); else l.ExitReadLock(); } }

    /// <summary>Shared computation: identical study configurations are computed once per series.</summary>
    public Study GetOrAddStudy(Study candidate)
    {
        string key = candidate.Key;
        using (Read()) if (_studies.TryGetValue(key, out var s)) return s;
        using (Write())
        {
            if (_studies.TryGetValue(key, out var s)) return s;
            candidate.ComputeAll(Bars, Annotations);
            _studies[key] = candidate;
            return candidate;
        }
    }

    public IDisposable Subscribe(Action<int, bool, double> onChanged)
    {
        Interlocked.Increment(ref _subscribers);
        Changed += onChanged;
        return new Unsub(this, onChanged);
    }
    sealed class Unsub(SharedSeries s, Action<int, bool, double> h) : IDisposable
    {
        int done;
        public void Dispose() { if (Interlocked.Exchange(ref done, 1) == 0) { s.Changed -= h; Interlocked.Decrement(ref s._subscribers); } }
    }

    /// <summary>Engine thread: apply one market update (forming bar change, every TicksPerBar-th tick a new bar).</summary>
    public void ApplyTick(double stampMs)
    {
        int first; bool appended = false;
        using (Write())
        {
            var b = Bars;
            if (++_tickInBar >= TicksPerBar)
            {
                _tickInBar = 0;
                var (o, h, l, c, v) = MarketData.NextBar(_rng, b.Close[b.Count - 1], _vol);
                b.Add(Tf.Next(b.Time[b.Count - 1], Timeframe), o, Math.Max(o, c), Math.Min(o, c), o, v * 0.05);
                appended = true;
            }
            else
            {
                int i = b.Count - 1; double c = b.Close[i] * (1 + _rng.NextGaussian() * _vol * 0.15);
                b.Close[i] = c; if (c > b.High[i]) b.High[i] = c; if (c < b.Low[i]) b.Low[i] = c; b.Volume[i] += _rng.NextDouble() * 60;
            }
            foreach (var s in _studies.Values) s.UpdateTail(b, Annotations, appended);
            first = appended ? b.Count - 2 : b.Count - 1;
            Version++;
        }
        Changed?.Invoke(first, appended, stampMs);
    }
}
