namespace DevCraft.Core.Api.Contracts;

/// <summary>A comment or run report; <c>Announce</c> is the optional spoken summary of the outcome (WI-140 R1.1).</summary>
public sealed record CommentRequest(string? Comment, string? Announce = null);
