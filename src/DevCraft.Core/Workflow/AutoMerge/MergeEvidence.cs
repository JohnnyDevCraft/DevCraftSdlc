namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// What GitHub, or the local Build &amp; Test run, says about the commit to merge (WI-145 R19 to R22, R34 to R37). Only
/// <paramref name="Satisfied"/> with a known head lets a merge go ahead; the reasons say what is missing.
/// </summary>
public sealed record MergeEvidence(string? Head, bool Satisfied, IReadOnlyList<AutoMergeReason> Reasons);
