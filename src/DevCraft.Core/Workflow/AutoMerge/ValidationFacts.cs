using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>Everything the decision about one Build &amp; Test run reads (WI-145 R34, R35), gathered by DevCraft after the run ended.</summary>
public sealed record ValidationFacts(
    AgentRunOutcome? RunOutcome,
    AgentRunEndReason? EndReason,
    string? AgentOutcome,
    IReadOnlyList<ValidationCommand> Commands,
    bool TrackedChanges,
    bool FolderMoved,
    bool HeadChanged,
    bool BaseChanged);
