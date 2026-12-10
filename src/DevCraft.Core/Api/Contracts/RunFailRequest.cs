namespace DevCraft.Core.Api.Contracts;

/// <summary>A run that could not do its job; <c>Announce</c> is the optional spoken summary of the outcome (WI-140 R1.1).</summary>
public sealed record RunFailRequest(string? Reason, bool? AuthRequired = null, string? Announce = null);
