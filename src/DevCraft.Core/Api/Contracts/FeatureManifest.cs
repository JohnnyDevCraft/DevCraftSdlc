namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// The Feature Resource Manifest returned by <c>GET /api/features/{id}/context</c> (WI-132 R1): metadata, required
/// resource collections and the iteration-required logs, all bounded to one response. <see cref="Revision"/> changes
/// when any referenced resource or the required selection changes.
/// </summary>
public sealed record FeatureManifest(
    int SchemaVersion,
    string Revision,
    Guid? RunId,
    string ReadingRules,
    ManifestFeature Feature,
    ManifestWorkItem WorkItem,
    ManifestProject Project,
    IReadOnlyList<ManifestSibling> Siblings,
    IReadOnlyList<ManifestCollection> Collections,
    ManifestLinks Links,
    ManifestNextStep NextStep)
{
    /// <summary>2 adds the Work Item's automation level and the next step (WI-140 R3.4).</summary>
    public const int CurrentSchemaVersion = 2;
}
