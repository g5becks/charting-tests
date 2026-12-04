namespace ChartEval.Engine;

/// <summary>
/// Growable, contiguous numeric buffer (struct-of-arrays storage). This is how the indicator
/// engine is assumed to hold data: one primitive array per column, no per-point objects.
/// Consumers may read <see cref="RawArray"/> directly (valid for indices &lt; Count; the array
/// instance changes when capacity grows).
/// </summary>
public sealed class NumBuffer<T> where T : unmanaged
{
    T[] _items;
    int _count;

    public NumBuffer(int capacity = 16) => _items = new T[Math.Max(16, capacity)];

    public int Count => _count;
    public T[] RawArray => _items;
    public Span<T> Span => _items.AsSpan(0, _count);
    public ReadOnlySpan<T> ReadOnlySpan => _items.AsSpan(0, _count);
    public ReadOnlyMemory<T> Memory => _items.AsMemory(0, _count);

    public ref T this[int i]
    {
        get
        {
            if ((uint)i >= (uint)_count) throw new IndexOutOfRangeException();
            return ref _items[i];
        }
    }

    public void Add(T v)
    {
        if (_count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
        _items[_count++] = v;
    }

    public void Resize(int count)
    {
        if (count > _items.Length) Array.Resize(ref _items, Math.Max(count, _items.Length * 2));
        _count = count;
    }
}
