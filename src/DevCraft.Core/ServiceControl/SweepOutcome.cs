namespace DevCraft.Core.ServiceControl;

/// <summary>What happened to one leftover service process (WI-160 R4).</summary>
public enum SweepOutcome
{
    /// <summary>It ended after the graceful request.</summary>
    Graceful,

    /// <summary>It had to be ended by force.</summary>
    Forced,

    /// <summary>It still runs.</summary>
    Remaining,

    /// <summary>It may be an agent's <c>mcp</c> server: its arguments could not be read, so nothing was done to it.</summary>
    Unidentified,
}
