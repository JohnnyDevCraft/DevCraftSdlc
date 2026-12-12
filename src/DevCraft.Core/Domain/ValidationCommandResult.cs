namespace DevCraft.Core.Domain;

/// <summary>How a validation command ended (WI-145 R33). Null on the row means it still runs.</summary>
public enum ValidationCommandResult
{
    /// <summary>The command ended by itself; its exit code says whether it passed.</summary>
    Exited,
    TimedOut,
    Canceled,
}
