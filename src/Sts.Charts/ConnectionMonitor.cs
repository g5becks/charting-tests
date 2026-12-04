namespace Sts.Charts;

/// <summary>Optional (Interactive Server only): tells charts when the circuit's connection drops and comes back, so they
/// stop pushing frames into a dead connection and resynchronise their window after reconnecting.</summary>
public interface IConnectionMonitor
{
    bool IsUp { get; }
    event Action<bool>? Changed;
}
