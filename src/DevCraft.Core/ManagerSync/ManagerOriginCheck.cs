namespace DevCraft.Core.ManagerSync;

/// <summary>The outcome of checking a Manager origin: the normalized origin, or the reason it was refused.</summary>
public sealed record ManagerOriginCheck(string? Origin, string? Error)
{
    public bool Ok => Error is null;
}
