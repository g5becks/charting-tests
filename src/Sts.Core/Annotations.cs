namespace Sts.Core;

public enum AnnKind { TrendLine, HLine, VLine, Rect, Label, Marker, Fib }

/// <summary>Library-neutral annotation anchored on market timestamps + prices (stable across data windows).
/// I1/I2 are global bar indices resolved by the engine so a renderer can place anchors outside its loaded window.</summary>
public sealed record Annotation(string Id, AnnKind Kind, string Pane, long T1, double P1, long T2, double P2,
    string Color, string? Text = null, string Style = "solid", string? Shape = null, string Owner = "user", int I1 = -1, int I2 = -1);

public readonly record struct AnnChange(string Id, Annotation? Item);

/// <summary>Annotation store. Single-reader use: Drain() the pending changes. Shared (engine-owned) use: every reader keeps
/// its own cursor and calls ChangesSince(cursor) — the log is bounded; a reader that falls behind gets a full resend.</summary>
public sealed class AnnotationSet
{
    const int MaxLog = 20_000;
    readonly Dictionary<string, Annotation> _items = new();
    readonly Dictionary<string, Annotation?> _pending = new();
    readonly List<(long seq, AnnChange ch)> _log = new();
    long _seq;
    public IReadOnlyCollection<Annotation> Items => _items.Values;
    public int Count => _items.Count;
    public long Sequence => _seq;
    public long Upserts, Removes;

    public void Upsert(Annotation a)
    {
        if (_items.TryGetValue(a.Id, out var old) && old == a) return;
        _items[a.Id] = a; _pending[a.Id] = a; Upserts++; Log(new(a.Id, a));
    }
    public void Remove(string id) { if (_items.Remove(id)) { _pending[id] = null; Removes++; Log(new(id, null)); } }
    public void RemoveOwner(string owner) { foreach (var id in _items.Values.Where(a => a.Owner == owner).Select(a => a.Id).ToList()) Remove(id); }
    public Annotation? Get(string id) => _items.GetValueOrDefault(id);
    public bool HasPending => _pending.Count > 0;
    public List<AnnChange> Drain() { var l = _pending.Select(kv => new AnnChange(kv.Key, kv.Value)).ToList(); _pending.Clear(); return l; }
    public void ClearPending() => _pending.Clear();

    void Log(AnnChange ch)
    {
        _log.Add((++_seq, ch));
        if (_log.Count > MaxLog) _log.RemoveRange(0, _log.Count - MaxLog / 2);
    }
    /// <summary>Changes after cursor (latest per id). Returns null when the cursor fell out of the log (caller resends all).</summary>
    public List<AnnChange>? ChangesSince(long cursor, out long now)
    {
        now = _seq;
        if (cursor == _seq) return [];
        if (_log.Count == 0 || _log[0].seq > cursor + 1) return null;
        var latest = new Dictionary<string, AnnChange>();
        for (int i = _log.Count - 1; i >= 0 && _log[i].seq > cursor; i--) latest.TryAdd(_log[i].ch.Id, _log[i].ch);
        return latest.Values.ToList();
    }
}
