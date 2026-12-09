namespace DevCraft.Core.Api.Contracts;

/// <summary>Where to read the manifest again and the full log history (WI-132 R1.1, R2.1).</summary>
public sealed record ManifestLinks(string Self, string LogIndex, string? Acknowledge);
