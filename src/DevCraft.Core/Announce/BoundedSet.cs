namespace DevCraft.Core.Announce;

/// <summary>A set that forgets its oldest items past a capacity. Not thread-safe; callers lock.</summary>
internal sealed class BoundedSet<T>(int capacity) where T : notnull
{
    private readonly HashSet<T> _items = [];
    private readonly Queue<T> _order = new();

    /// <summary>Adds the item; false when it was already present.</summary>
    public bool Add(T item)
    {
        if (!_items.Add(item))
        {
            return false;
        }

        _order.Enqueue(item);
        while (_order.Count > capacity)
        {
            _items.Remove(_order.Dequeue());
        }

        return true;
    }
}
