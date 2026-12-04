using Microsoft.AspNetCore.Components.Server.Circuits;
using Sts.Charts;

namespace Sts.AppHost;

/// <summary>Per-circuit connection state for the charts (scoped = one per circuit).</summary>
public sealed class CircuitConnection : CircuitHandler, IConnectionMonitor
{
    public bool IsUp { get; private set; } = true;
    public event Action<bool>? Changed;
    public static int OpenCircuits, ConnectedCircuits;
    public static readonly System.Collections.Concurrent.ConcurrentQueue<string> Timeline = new();
    static void Note(Circuit c, string what) { if (Timeline.Count < 5000) Timeline.Enqueue(DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + c.Id[..8] + " " + what); }
    public static long CircuitsOpenedTotal, CircuitsClosedTotal;
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken ct) { Interlocked.Increment(ref OpenCircuits); Interlocked.Increment(ref CircuitsOpenedTotal); Note(circuit, "opened"); return Task.CompletedTask; }
    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken ct) { Interlocked.Decrement(ref OpenCircuits); Interlocked.Increment(ref CircuitsClosedTotal); Note(circuit, "closed"); return Task.CompletedTask; }
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken ct) { IsUp = false; Interlocked.Decrement(ref ConnectedCircuits); Note(circuit, "down"); Changed?.Invoke(false); return Task.CompletedTask; }
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken ct)
    {
        bool was = IsUp; IsUp = true; Interlocked.Increment(ref ConnectedCircuits); Note(circuit, "up");
        if (!was) Changed?.Invoke(true);
        return Task.CompletedTask;
    }
}
