namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The bounded starting point for an agent (WI-8 R4): essentials, the run, the log summary and first index page, the
/// handoff and a manifest of every resource. It always fits <see cref="ResponseBudget"/>; when the manifest does not,
/// read the rest from <see cref="ManifestNextPath"/>.
/// </summary>
public sealed record FeatureBootstrap(
    FeatureEssentials Feature,
    WorkItemEssentials WorkItem,
    RunEssentials? Run,
    ProjectEssentials Project,
    FeatureLogSummary LogSummary,
    LogIndexPage Logs,
    HandoffLink Handoff,
    IReadOnlyList<ManifestEntry> Manifest,
    bool ManifestHasMore,
    string? ManifestNextPath,
    BudgetInfo Budget);
