namespace DevCraft.Core.Retrieval;

/// <summary>One page of a collection: the items returned and how many of the offered items remain.</summary>
public sealed record CollectionPage<T>(IReadOnlyList<T> Items, int Remaining)
{
    public bool HasMore => Remaining > 0;
}
