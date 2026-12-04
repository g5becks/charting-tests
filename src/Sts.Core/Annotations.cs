namespace Sts.Core;

public enum AnnKind { TrendLine, HLine, VLine, Rect, Label, Marker, Fib }

/// <summary>Library-neutral annotation anchored on market timestamps + prices (stable across data windows).
/// I1/I2 are global bar indices resolved by the engine so a renderer can place anchors outside its loaded window.</summary>
public sealed record Annotation(string Id, AnnKind Kind, string Pane, long T1, double P1, long T2, double P2,
    string Color, string? Text = null, string Style = "solid", string? Shape = null, string Owner = "user", int I1 = -1, int I2 = -1);

public readonly record struct AnnChange(string Id, Annotation? Item);

/// <summary>Per-chart annotation store with a pending change log (drained into the next frame sent to JS).</summary>
public sealed class AnnotationSet
{
    readonly Dictionary<string, Annotation> _items = new();
    readonly Dictionary<string, Annotation?> _pending = new();
    public IReadOnlyCollection<Annotation> Items => _items.Values;
    public int Count => _items.Count;
    public long Upserts, Removes;

    public void Upsert(Annotation a)
    {
        if (_items.TryGetValue(a.Id, out var old) && old == a) return;
        _items[a.Id] = a; _pending[a.Id] = a; Upserts++;
    }
    public void Remove(string id) { if (_items.Remove(id)) { _pending[id] = null; Removes++; } }
    public void RemoveOwner(string owner) { foreach (var id in _items.Values.Where(a => a.Owner == owner).Select(a => a.Id).ToList()) Remove(id); }
    public Annotation? Get(string id) => _items.GetValueOrDefault(id);
    public bool HasPending => _pending.Count > 0;
    public List<AnnChange> Drain() { var l = _pending.Select(kv => new AnnChange(kv.Key, kv.Value)).ToList(); _pending.Clear(); return l; }
    public void ClearPending() => _pending.Clear();
}
