using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/features/{id}</c>.</summary>
public sealed record FeatureDetailResponse(
    FeatureCard Card,
    bool WaitingForRepoGroup,
    string? Description,
    IReadOnlyList<FeatureDocView> Docs,
    IReadOnlyList<FeatureLogView> Logs,
    IReadOnlyList<AgentRun> Runs,
    IReadOnlyList<AutoMergeReasonView>? AutoMergeReasons = null,
    ValidationView? Validation = null);
