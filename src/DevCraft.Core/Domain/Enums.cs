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

/// <summary>Feature document types. The work item dossier lives on <see cref="WorkItem.Dossier"/> (CL-014).</summary>
public enum FileType
{
    PRDossier,
    Communication,
    Spec,
    Research,
    Tasks,
    Analysis,
    Issues,
    Results,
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
