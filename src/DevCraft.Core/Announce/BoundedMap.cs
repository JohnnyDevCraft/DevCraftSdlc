namespace DevCraft.Core.Announce;

/// <summary>A map that forgets its least recently set keys past a capacity. Not thread-safe; callers lock.</summary>
internal sealed class BoundedMap<TKey, TValue>(int capacity) where TKey : notnull
{
    private readonly Dictionary<TKey, (TValue Value, long Stamp)> _items = [];
    private long _clock;

    public bool TryGet(TKey key, out TValue value)
    {
        if (_items.TryGetValue(key, out var item))
        {
            value = item.Value;
            return true;
        }

        value = default!;
        return false;
    }

    public void Set(TKey key, TValue value)
    {
        _items[key] = (value, ++_clock);
        if (_items.Count > capacity)
        {
            _items.Remove(_items.MinBy(i => i.Value.Stamp).Key);
        }
    }
}
