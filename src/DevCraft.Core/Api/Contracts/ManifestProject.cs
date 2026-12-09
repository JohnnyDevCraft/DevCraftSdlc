namespace DevCraft.Core.Api.Contracts;

/// <summary>The Project's metadata in the manifest (WI-132 R1.2); its documents are in the projectDocuments collection.</summary>
public sealed record ManifestProject(Guid Id, string Name, TextField Description, string? RemoteRepoUrl);
