namespace DevCraft.Core.FeatureReads;

/// <summary>The Project's identity and repository; its documents are in the manifest.</summary>
public sealed record ProjectEssentials(Guid Id, string Name, string RemoteRepoUrl);
