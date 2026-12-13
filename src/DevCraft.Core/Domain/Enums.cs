namespace DevCraft.Core.Domain;

public enum WorkItemSystem
{
    AdHoc,
    ADO,
    Jira,
    Trello,
    CustomUrl,
}

public enum WorkItemStatus
{
    Unapproved,
    Ready,
    InProgress,
    Blocked,
    Complete,
    Canceled,
}

/// <summary>
/// Feature document types. The dossier lives on <see cref="WorkItem.Dossier"/>; Work Init copies it to each Feature as
/// <see cref="WorkItemDossier"/> (CL-036).
/// </summary>
public enum FileType
{
    WorkItemDossier,
    PRDossier,
    Communication,
    Spec,
    Research,
    Tasks,
    Analysis,
    Issues,
    Results,

    /// <summary>Any other file copied from a Version 1 feature folder, named by <see cref="FeatureDoc.FileName"/> (DB-16).</summary>
    Attachment,
}

/// <summary>Feature statuses in lifecycle order, then the terminal and side statuses.</summary>
public enum FeatureStatus
{
    Discovery,
    Clarification,
    Research,
    Planning,
    Analysis,
    Implementation,
    Approval,
    Complete,
    Canceled,
    Blocked,
}

public enum LogType
{
    Start,
    Block,
    Complete,
    Comment,
}

public enum LogContext
{
    Meeting,
    Project,
    Task,
    Interaction,
    General,
    Personal,
}

public enum SummaryType
{
    Daily,
    Weekly,
    Sprint,
    Month,
    Quarterly,
    Annually,
}

public enum AutomationLevel
{
    None,
    Gated,
    Full,
}

public enum AgentRunKind
{
    StepAgent,
    WorkInit,
    Import,
    Review,
    Blocked,

    /// <summary>A Situation summary at one level (R5, CL-008).</summary>
    Summary,

    /// <summary>Builds and tests a reviewed local-only Feature through DevCraft (WI-145 R32).</summary>
    BuildTest,
}

public enum AgentRunOutcome
{
    Completed,
    Blocked,
    Failed,
    TimedOut,
    Released,
    Canceled,
}

/// <summary>Who added a Project to a Work Item's Project list (CL-001). Trello labels count as the operator.</summary>
public enum ProjectLinkSource
{
    Operator,
    Agent,
}
