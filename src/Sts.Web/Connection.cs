using Microsoft.AspNetCore.Components.Server.Circuits;
using Sts.Charts;

/// <summary>Per-circuit connection state for the charts (scoped = one per circuit).</summary>
sealed class CircuitConnection : CircuitHandler, IConnectionMonitor
{
    public bool IsUp { get; private set; } = true;
    public event Action<bool>? Changed;
    public static int OpenCircuits;
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken ct) { Interlocked.Increment(ref OpenCircuits); return Task.CompletedTask; }
    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken ct) { Interlocked.Decrement(ref OpenCircuits); return Task.CompletedTask; }
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken ct) { IsUp = false; Changed?.Invoke(false); return Task.CompletedTask; }
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken ct)
    {
        bool was = IsUp; IsUp = true;
        if (!was) Changed?.Invoke(true);
        return Task.CompletedTask;
    }
}
