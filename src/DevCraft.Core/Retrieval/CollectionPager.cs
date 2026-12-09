namespace DevCraft.Core.Retrieval;

/// <summary>
/// Takes items from the front of a collection while the serialized page fits the budget and the item limit
/// (WI-132 R2.6). An item never disappears: one too large for a page on its own is shrunk, or sent alone.
/// </summary>
public static class CollectionPager
{
    public static CollectionPage<T> Page<T>(
        IReadOnlyList<T> items,
        Func<IReadOnlyList<T>, string> serialize,
        int budgetBytes = ResponseBudget.MaxResultBytes,
        int maxItems = ResponseBudget.MaxPageItems,
        Func<T, T>? shrink = null)
    {
        var count = Math.Min(items.Count, maxItems);
        if (count == 0)
        {
            return new CollectionPage<T>([], items.Count);
        }

        bool Fits(int n) => ResponseBudget.Fits(serialize(Take(items, n)), budgetBytes);

        if (!Fits(count))
        {
            int low = 0, high = count - 1;
            while (low < high)
            {
                var mid = low + ((high - low + 1) / 2);
                if (Fits(mid))
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }

            count = low;
        }

        if (count == 0)
        {
            var first = shrink is null ? items[0] : shrink(items[0]);
            return new CollectionPage<T>([first], items.Count - 1);
        }

        return new CollectionPage<T>(Take(items, count), items.Count - count);
    }

    private static List<T> Take<T>(IReadOnlyList<T> items, int count)
    {
        var list = new List<T>(count);
        for (var i = 0; i < count; i++)
        {
            list.Add(items[i]);
        }

        return list;
    }
}
