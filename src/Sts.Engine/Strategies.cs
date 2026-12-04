using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Sts.Core;
namespace Sts.Engine;

/// <summary>Latency histograms and counters for the engine (what "UI interference" would show up in).</summary>
public sealed class EngineMetrics
{
    readonly object _gate = new();
    readonly Dictionary<string, List<double>> _lag = new();
    public long Ticks, Evaluations, OrdersSubmitted, OrdersDuplicateRejected, DbWrites;
    public double DbWriteMsTotal;
    public void RecordLag(string what, double ms)
    {
        lock (_gate) { if (!_lag.TryGetValue(what, out var l)) _lag[what] = l = new(4096); if (l.Count >= 200_000) l.RemoveRange(0, 100_000); l.Add(ms); }
    }
    /// <summary>Percentiles since the last call (window), then reset.</summary>
    public Dictionary<string, double[]> TakeLagWindow()
    {
        lock (_gate)
        {
            var r = new Dictionary<string, double[]>();
            foreach (var (k, l) in _lag)
            {
                if (l.Count == 0) continue;
                var a = l.ToArray(); Array.Sort(a);
                r[k] = [a.Length, a[a.Length / 2], a[(int)(a.Length * 0.95)], a[(int)(a.Length * 0.99)], a[^1]];
                l.Clear();
            }
            return r;
        }
    }
}

/// <summary>Single active engine per data directory: an OS file lock (same machine) plus a SQLite lease row
/// (visible to every process using the database). Only the owner runs strategies or submits orders.</summary>
public sealed class EngineLease(EngineOptions options) : IDisposable
{
    FileStream? _lock;
    public string Owner { get; } = Environment.MachineName + ":" + Environment.ProcessId + ":" + Guid.NewGuid().ToString("N")[..8];
    public bool IsOwner { get; private set; }
    public string? Reason { get; private set; }
    public bool TryAcquire()
    {
        Directory.CreateDirectory(options.DataDirectory);
        try { _lock = new FileStream(Path.Combine(options.DataDirectory, "engine.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { Reason = "another engine process holds engine.lock in " + options.DataDirectory; return IsOwner = false; }
        return IsOwner = true;
    }
    public void Dispose() { _lock?.Dispose(); IsOwner = false; }
}

/// <summary>Persistence with one writer: orders (idempotent by client order id) and heartbeats, SQLite WAL.</summary>
public sealed class EngineStore : IAsyncDisposable
{
    readonly SqliteConnection _db;
    readonly Channel<(string id, string sym, string side, double px, long ts)> _q = Channel.CreateBounded<(string, string, string, double, long)>(new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
    readonly Task _writer; readonly EngineMetrics _m; readonly string _path;
    public EngineStore(EngineOptions o, EngineMetrics m)
    {
        _m = m; Directory.CreateDirectory(o.DataDirectory);
        _path = Path.Combine(o.DataDirectory, "engine.db");
        _db = new SqliteConnection("Data Source=" + _path);
        _db.Open();
        using (var c = _db.CreateCommand())
        {
            c.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; CREATE TABLE IF NOT EXISTS orders(id TEXT PRIMARY KEY, symbol TEXT, side TEXT, price REAL, ts INTEGER, owner TEXT); CREATE TABLE IF NOT EXISTS heartbeat(id INTEGER PRIMARY KEY CHECK(id=1), owner TEXT, ts INTEGER);";
            c.ExecuteNonQuery();
        }
        _writer = Task.Run(WriteLoop);
    }
    public string Owner { get; set; } = "";
    public ValueTask SubmitAsync(string id, string sym, string side, double px, long ts) => _q.Writer.WriteAsync((id, sym, side, px, ts));
    async Task WriteLoop()
    {
        await foreach (var o in _q.Reader.ReadAllAsync())
        {
            var sw = Stopwatch.StartNew();
            using var c = _db.CreateCommand();
            c.CommandText = "INSERT OR IGNORE INTO orders VALUES($id,$s,$side,$p,$t,$o); INSERT INTO heartbeat VALUES(1,$o,$t) ON CONFLICT(id) DO UPDATE SET owner=$o, ts=$t;";
            c.Parameters.AddWithValue("$id", o.id); c.Parameters.AddWithValue("$s", o.sym); c.Parameters.AddWithValue("$side", o.side);
            c.Parameters.AddWithValue("$p", o.px); c.Parameters.AddWithValue("$t", o.ts); c.Parameters.AddWithValue("$o", Owner);
            int n = c.ExecuteNonQuery();
            if (n < 2) Interlocked.Increment(ref _m.OrdersDuplicateRejected);
            Interlocked.Increment(ref _m.DbWrites); _m.DbWriteMsTotal += sw.Elapsed.TotalMilliseconds;
            _m.RecordLag("dbWrite", sw.Elapsed.TotalMilliseconds);
        }
    }
    public List<OrderRow> Recent(int max)
    {   // separate read-only connection: WAL readers never block the single writer
        using var c = new SqliteConnection("Data Source=" + _path + ";Mode=ReadOnly"); c.Open();
        using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT id,symbol,side,price,ts FROM orders ORDER BY ts DESC, id LIMIT $n"; cmd.Parameters.AddWithValue("$n", max);
        using var r = cmd.ExecuteReader(); var l = new List<OrderRow>();
        while (r.Read()) l.Add(new OrderRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetDouble(3), r.GetInt64(4)));
        return l;
    }
    public long CountOrders() { using var c = _db.CreateCommand(); c.CommandText = "SELECT COUNT(*) FROM orders"; return (long)c.ExecuteScalar()!; }
    public async ValueTask DisposeAsync() { _q.Writer.TryComplete(); try { await _writer.WaitAsync(TimeSpan.FromSeconds(5)); } catch { } _db.Dispose(); }
}

/// <summary>Simulated strategy loop: every 200 ms evaluates an MA cross on each watched symbol and submits idempotent
/// orders. Its scheduling lag is the "is the UI interfering with trading?" metric.</summary>
public sealed class StrategyRunner(MarketEngine engine, EngineLease lease, EngineStore store, EngineMetrics m, EngineOptions o) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!lease.TryAcquire() || !o.RunStrategies) return;   // standby: never trade without the lease
        store.Owner = lease.Owner;
        var series = o.Watchlist.Select(s => engine.Get(s, Timeframe.M5)).ToArray();
        var sw = Stopwatch.StartNew(); long n = 0; const double period = 200;
        while (!ct.IsCancellationRequested)
        {
            n++; double due = n * period, wait = due - sw.Elapsed.TotalMilliseconds;
            if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait), ct).ConfigureAwait(false);
            double lag = sw.Elapsed.TotalMilliseconds - due; m.RecordLag("strategy", lag);
            if (lag > 5 * period) n = (long)(sw.Elapsed.TotalMilliseconds / period);
            var t0 = Stopwatch.GetTimestamp();
            foreach (var s in series)
            {
                (string side, double px, long ts)? signal = null;
                using (s.Read())
                {
                    var b = s.Bars; int i = b.Count - 1; if (i < 31) continue;
                    double f0 = 0, s0 = 0, f1 = 0, s1 = 0;
                    for (int k = 0; k < 30; k++) { s1 += b.Close[i - k]; s0 += b.Close[i - 1 - k]; if (k < 10) { f1 += b.Close[i - k]; f0 += b.Close[i - 1 - k]; } }
                    f0 /= 10; f1 /= 10; s0 /= 30; s1 /= 30;
                    if (f0 <= s0 && f1 > s1) signal = ("BUY", b.Close[i], b.Time[i]); else if (f0 >= s0 && f1 < s1) signal = ("SELL", b.Close[i], b.Time[i]);
                }
                Interlocked.Increment(ref m.Evaluations);
                if (signal is { } sg)
                {   // client order id is deterministic per bar: a retry or a second engine can never double-submit
                    await store.SubmitAsync(s.Symbol + ":" + sg.ts + ":" + sg.side, s.Symbol, sg.side, sg.px, sg.ts);
                    Interlocked.Increment(ref m.OrdersSubmitted);
                }
            }
            m.RecordLag("strategyEval", Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }
    }
}

public static class EngineRegistration
{
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddStsEngine(this Microsoft.Extensions.DependencyInjection.IServiceCollection services, Action<EngineOptions>? configure = null)
    {
        var o = new EngineOptions(); configure?.Invoke(o);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, o);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<EngineMetrics>(services);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<EngineLease>(services);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<EngineStore>(services);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<MarketEngine>(services);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<StrategyRunner>(services);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<IMarketView, MarketView>(services);
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<ISharedSourceProvider>(services, sp => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<MarketEngine>(sp));
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<IHostedService>(services, sp => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<MarketEngine>(sp));
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<IHostedService>(services, sp => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<StrategyRunner>(sp));
        return services;
    }
}
