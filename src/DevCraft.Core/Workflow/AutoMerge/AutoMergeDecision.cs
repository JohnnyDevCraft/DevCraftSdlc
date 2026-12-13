using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>The evaluator's answer (WI-145 R6, R7): the status, at least one reason with the most important first, and both switches.</summary>
public sealed record AutoMergeDecision(AutoMergeStatus Status, IReadOnlyList<AutoMergeReason> Reasons, bool ProjectSwitch, bool ServiceSwitch)
{
    public AutoMergeReason Reason => Reasons[0];

    public bool SwitchesOn => ProjectSwitch && ServiceSwitch;

    /// <summary>The effective state, naming the switch that is off.</summary>
    public string SwitchText => AutoMergeReasons.SwitchText(ProjectSwitch, ServiceSwitch);
}
