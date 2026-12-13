namespace DevCraft.Core.Api.Contracts;

/// <summary>The end of a Build &amp; Test run: <c>finished</c> or <c>blocked</c>. The counts are the agent's own (WI-145 P7).</summary>
public sealed record ValidationReportRequest(string? Outcome, string? Comment, int? TestsPassed = null, int? TestsFailed = null, string? Announce = null);
