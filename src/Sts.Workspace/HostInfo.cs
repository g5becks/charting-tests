namespace Sts.Workspace;

/// <summary>Supplied by each host (web / Photino / MAUI): name and where benchmark results go. Everything else is shared.</summary>
public interface IHostInfo
{
    string Name { get; }
    Task WriteResultAsync(string name, string json);
    void Done() { }
    string? StartPath => null;
    /// <summary>Desktop hosts: capture the window contents (benchmark evidence). Null when unsupported.</summary>
    Task<string?> SnapshotAsync(string name) => Task.FromResult<string?>(null);
}
