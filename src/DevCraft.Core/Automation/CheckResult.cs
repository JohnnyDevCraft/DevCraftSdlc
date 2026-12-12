namespace DevCraft.Core.Automation;

/// <summary>What one check means for a merge (WI-145 R15).</summary>
public enum CheckResult
{
    Passed,

    /// <summary>Neutral or skipped: it does not stop a merge and does not count as a passed check.</summary>
    Acceptable,
    Pending,
    Failed,

    /// <summary>A value DevCraft does not know: it waits.</summary>
    Unknown,
}
