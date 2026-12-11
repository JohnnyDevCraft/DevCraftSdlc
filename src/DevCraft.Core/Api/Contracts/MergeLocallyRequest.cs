namespace DevCraft.Core.Api.Contracts;

/// <summary>Merge Locally (WI-143 R10.2): unconfirmed previews; confirmed merges the commit the preview showed.</summary>
public sealed record MergeLocallyRequest(bool Confirmed, string? ExpectedCommit = null);
