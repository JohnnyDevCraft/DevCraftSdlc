namespace DevCraft.Core.Api.Contracts;

/// <summary>An Implementation run's pull request report; <c>Announce</c> is the optional spoken summary of the outcome (WI-140 R1.1).</summary>
public sealed record ImplementationReportRequest(string? PrTitle, string? PrDescription, string? Branch, string? Announce = null);
