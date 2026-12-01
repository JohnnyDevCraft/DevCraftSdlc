using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

public static class FeatureLifecycle
{
    /// <summary>Statuses an agent works in, in order.</summary>
    public static readonly FeatureStatus[] AgentSteps =
    [
        FeatureStatus.Discovery,
        FeatureStatus.Clarification,
        FeatureStatus.Research,
        FeatureStatus.Planning,
        FeatureStatus.Analysis,
        FeatureStatus.Implementation,
    ];

    /// <summary>Board column order (UI-6, UI-14).</summary>
    public static readonly FeatureStatus[] BoardColumns =
    [
        FeatureStatus.Discovery,
        FeatureStatus.Clarification,
        FeatureStatus.Research,
        FeatureStatus.Planning,
        FeatureStatus.Analysis,
        FeatureStatus.Implementation,
        FeatureStatus.Approval,
        FeatureStatus.Blocked,
        FeatureStatus.Complete,
        FeatureStatus.Canceled,
    ];

    public static bool IsOpen(FeatureStatus status) =>
        status is not (FeatureStatus.Complete or FeatureStatus.Canceled);

    /// <summary>The next status for a plain advance. Implementation advances only through pull request creation.</summary>
    public static FeatureStatus? NextAfter(FeatureStatus status) => status switch
    {
        FeatureStatus.Discovery => FeatureStatus.Clarification,
        FeatureStatus.Clarification => FeatureStatus.Research,
        FeatureStatus.Research => FeatureStatus.Planning,
        FeatureStatus.Planning => FeatureStatus.Analysis,
        FeatureStatus.Analysis => FeatureStatus.Implementation,
        _ => null,
    };
}
