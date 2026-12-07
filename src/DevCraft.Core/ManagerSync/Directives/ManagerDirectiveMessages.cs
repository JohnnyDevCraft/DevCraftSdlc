namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>The plain reasons reported to Manager with a directive's result (R29, R29a, R33a).</summary>
public static class ManagerDirectiveMessages
{
    /// <summary>The exact R33a text (C10).</summary>
    public const string WorkItemInstructions = "Work Items do not accept instructions; use DismissWorkItemError or RerunWorkItemInit";

    public const string PayloadNotAccepted =
        "DevCraft does not accept directive payloads; parameters must travel in instructions and target_status.";

    public const string InstructionsTooLong =
        "The directive's instructions are longer than 8 KB; DevCraft accepts at most 8 KB of remote text per directive.";

    /// <summary>Instructions that imitate the untrusted-block markers (PR #8 review 3, security finding 1).</summary>
    public const string InstructionsImitateMarkers =
        "The directive's instructions imitate DevCraft's remote instruction markers; DevCraft does not accept them.";

    public const string Expired = "The directive expired before DevCraft could run it.";

    public const string ReturnTransition = "ReturnFeature only returns a Feature from Approval to Implementation.";

    public const string MoveTransition = "MoveFeature only moves a Feature from Implementation to Approval or from Implementation to Complete.";

    public const string NoErrorToDismiss = "There is no error to dismiss.";

    public const string ErrorNewerThanDirective =
        "The Work Item's error was raised after the directive was queued, or within 5 seconds of it; it was kept so it can be seen.";

    public const string ErrorTimeUnknown = "DevCraft cannot tell whether the Work Item's error is older than the directive; it was kept.";

    public static string UnknownType(string type) => $"DevCraft does not support the directive type '{type}'.";

    public static string NoTarget(string type) => $"The {type} directive names no target this DevCraft can find.";

    public static string TargetMissing(string noun) => $"The {noun} does not exist on this DevCraft.";

    public static string StatusChanged(string noun, string current, string expected) =>
        $"The {noun} is now {current}, not {expected}.";

    public static string RevisionChanged(string noun, long? current, long expected) =>
        $"The {noun} changed after the directive was queued (revision {current?.ToString() ?? "none"}, expected {expected}).";

    public static string InstructionsRequired(string type) => $"{type} needs instructions; none were given.";

    public static string NotAllowedTarget(string allowed, string? target) => $"{allowed} '{target}' is not allowed.";

    public static string Applied(string type) => $"{type} applied.";

    public static string Failed(string type) => $"DevCraft could not apply {type}; see the DevCraft service log.";

    public static string NotRun(string status) => $"Manager answered {status} to the acknowledgement; the directive was not run.";
}
