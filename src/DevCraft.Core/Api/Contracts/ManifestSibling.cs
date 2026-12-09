using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>Another Feature of the same Work Item (WI-132 R1.2).</summary>
public sealed record ManifestSibling(Guid Id, string Name, FeatureStatus Status, Guid ProjectId, string Project);
