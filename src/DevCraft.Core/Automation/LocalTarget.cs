namespace DevCraft.Core.Automation;

/// <summary>A local-only repository's resolved base branch, passed to the Implementation prompt (WI-143 R6.6, R7.1).</summary>
public sealed record LocalTarget(string BaseBranch);
