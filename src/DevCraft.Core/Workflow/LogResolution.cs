namespace DevCraft.Core.Workflow;

/// <summary>Who can record a resolution on a Feature log entry (WI-132 R3.8), as stored in <c>FeatureLog.ResolvedBy</c>.</summary>
public static class LogResolution
{
    public const string Operator = "Operator";
    public const string Agent = "Agent";
    public const string DevCraft = "DevCraft";

    /// <summary>The note on DevCraft's own status notices, resolved when written (WI-132 D1).</summary>
    public const string SystemNote = "DevCraft status notice; recorded as resolved when written.";
}
