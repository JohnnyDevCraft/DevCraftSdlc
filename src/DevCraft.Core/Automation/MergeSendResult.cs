namespace DevCraft.Core.Automation;

/// <summary>What <c>gh</c> said about the request. It proves nothing: only reading the pull request again does (R27).</summary>
/// <param name="Refused">GitHub answered no; otherwise a missing <c>Ok</c> means the outcome is unknown.</param>
public sealed record MergeSendResult(bool Ok, bool Refused, string? Error);
