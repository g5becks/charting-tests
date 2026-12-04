using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
namespace Sts.Engine;

/// <summary>Benchmark side channel (off unless STS_METRICS is set): one JSON line every few seconds with process,
/// GC, thread-pool and engine-latency figures. No network endpoint.</summary>
public sealed class MetricsLogger(MarketEngine engine, EngineMetrics m, EngineStore store, EngineLease lease, Func<Dictionary<string, object?>>? extra = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var path = Environment.GetEnvironmentVariable("STS_METRICS"); if (string.IsNullOrEmpty(path)) return;
        double period = double.TryParse(Environment.GetEnvironmentVariable("STS_METRICS_SEC"), out var s) ? s : 5;
        using var w = new StreamWriter(path, append: true) { AutoFlush = true };
        var p = Process.GetCurrentProcess(); var cpu0 = p.TotalProcessorTime; var t0 = Stopwatch.GetTimestamp(); long alloc0 = GC.GetTotalAllocatedBytes();
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(period), ct); } catch (OperationCanceledException) { break; }
            p.Refresh(); var gi = GC.GetGCMemoryInfo();
            ThreadPool.GetAvailableThreads(out int wt, out _); ThreadPool.GetMaxThreads(out int mt, out _);
            double wall = Stopwatch.GetElapsedTime(t0).TotalMilliseconds; var cpu = p.TotalProcessorTime; long alloc = GC.GetTotalAllocatedBytes();
            var row = new Dictionary<string, object?>
            {
                ["t"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["rssMB"] = p.WorkingSet64 / 1048576.0, ["privateMB"] = p.PrivateMemorySize64 / 1048576.0,
                ["managedMB"] = GC.GetTotalMemory(false) / 1048576.0, ["heapMB"] = gi.HeapSizeBytes / 1048576.0, ["fragMB"] = gi.FragmentedBytes / 1048576.0,
                ["allocMBps"] = (alloc - alloc0) / 1048576.0 / (wall / 1000), ["cpuPct"] = (cpu - cpu0).TotalMilliseconds / wall * 100,
                ["gen0"] = GC.CollectionCount(0), ["gen1"] = GC.CollectionCount(1), ["gen2"] = GC.CollectionCount(2), ["pauseMs"] = GC.GetTotalPauseDuration().TotalMilliseconds,
                ["threads"] = p.Threads.Count, ["tpBusy"] = mt - wt, ["tpQueue"] = ThreadPool.PendingWorkItemCount,
                ["series"] = engine.SeriesCount, ["subscribers"] = engine.All.Sum(x => x.Subscribers), ["studies"] = engine.All.Sum(x => x.StudyCount),
                ["ticks"] = m.Ticks, ["evals"] = m.Evaluations, ["orders"] = m.OrdersSubmitted, ["dupRejected"] = m.OrdersDuplicateRejected, ["dbWrites"] = m.DbWrites,
                ["leaseOwner"] = lease.IsOwner, ["lag"] = m.TakeLagWindow(),
            };
            if (extra is not null) foreach (var (k, v) in extra()) row[k] = v;
            w.WriteLine(JsonSerializer.Serialize(row, MetricsJson.Default.DictionaryStringObject));
            cpu0 = cpu; t0 = Stopwatch.GetTimestamp(); alloc0 = alloc;
        }
    }
}
