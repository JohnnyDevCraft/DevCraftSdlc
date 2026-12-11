namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// The answer of Merge Locally and Recheck (WI-143 R10): <c>Outcome</c> is Preview, Refused, Merged, MergedManually or
/// Failed. A preview carries a <c>Warning</c> to confirm and the <c>Preview</c>; a refusal or failure carries <c>Error</c>
/// and, for a conflict, the conflicting paths.
/// </summary>
public sealed record MergeLocallyResponse(
    bool Ok,
    string Outcome,
    string Message,
    string? Warning,
    string? Error,
    string? ConfirmationReasons,
    MergeLocallyPreview? Preview,
    IReadOnlyList<string> Conflicts);
