namespace DevCraft.Core.Domain;

public class WorkItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>DevCraft's own short number, shown as <c>WI-{Number}</c> (AU-25).</summary>
    public int Number { get; set; }

    public string Name { get; set; } = "";
    public string? Description { get; set; }

    /// <summary>Reproduction steps (SA-9).</summary>
    public string? RepoSteps { get; set; }

    public string? AcceptanceCriteria { get; set; }
    public string? Dossier { get; set; }
    public WorkItemSystem System { get; set; } = WorkItemSystem.AdHoc;
    public string? ExternalId { get; set; }
    public string? ExternalUrl { get; set; }
    public DateTime DateCreated { get; set; } = DateTime.UtcNow;
    public WorkItemStatus Status { get; set; } = WorkItemStatus.Unapproved;
    public DateTime? DateCompleted { get; set; }
    public AutomationLevel AutomationLevel { get; set; } = AutomationLevel.None;

    /// <summary>
    /// The last failure of a Work Init or import run, shown to the operator. Write it only through
    /// <see cref="SetError"/> and <see cref="ClearError"/>, so the text and <see cref="LastErrorAt"/> never drift apart.
    /// </summary>
    public string? LastError { get; set; }

    /// <summary>When <see cref="LastError"/> was raised (UTC, whole microseconds). Null for errors raised before schema 7.</summary>
    public DateTime? LastErrorAt { get; set; }

    /// <summary>
    /// The <see cref="LastErrorAt"/> of the error the operator dismissed (UTC). For a legacy error with no time it is the
    /// time of the dismissal.
    /// </summary>
    public DateTime? LastErrorDismissedAt { get; set; }

    /// <summary>
    /// True when the operator dismissed the current error: a dismissal exists and is not older than the error. A later
    /// error, even with the same text, has a newer <see cref="LastErrorAt"/> and shows again.
    /// </summary>
    public bool LastErrorDismissed =>
        LastErrorDismissedAt is { } dismissed && (LastErrorAt is null || dismissed >= LastErrorAt.Value);

    /// <summary>Records a failure and when it happened. The time is truncated to whole microseconds (MySQL datetime(6)).</summary>
    public void SetError(string message, DateTime utcNow)
    {
        LastError = message;
        LastErrorAt = TruncateToMicroseconds(utcNow);
    }

    /// <summary>Clears the failure and its time.</summary>
    public void ClearError()
    {
        LastError = null;
        LastErrorAt = null;
    }

    /// <summary>
    /// Records that the operator dismissed the current failure. The dismissal is stamped with the error's own time, so a
    /// newer error raised while the dismiss is in flight is never hidden; <paramref name="utcNow"/> is used only for a
    /// legacy error with no time.
    /// </summary>
    public void DismissError(DateTime utcNow) => LastErrorDismissedAt = LastErrorAt ?? TruncateToMicroseconds(utcNow);

    /// <summary>Drops sub-microsecond ticks so a time stored on any provider compares equal to the one sent back.</summary>
    public static DateTime TruncateToMicroseconds(DateTime value) =>
        new(value.Ticks - value.Ticks % 10, value.Kind);

    /// <summary>
    /// A Work Init plan waiting for an available Repo Group (JSON; RG-16). DevCraft assigns it on a later pass without
    /// rerunning the agent, then clears it.
    /// </summary>
    public string? InitPlan { get; set; }

    public List<WorkItemProject> Projects { get; set; } = [];
    public List<Feature> Features { get; set; } = [];

    public string DisplayNumber => $"WI-{Number}";

    /// <summary>The ID used in pull request titles: the tracker's ID, or DevCraft's number.</summary>
    public string TitleId => string.IsNullOrWhiteSpace(ExternalId) ? DisplayNumber : ExternalId!;
}

/// <summary>
/// One entry of a Work Item's Project list (SA-13, CL-001): Writes, or Reference Only (<see cref="Writes"/> false) for a
/// Project the work reads and reviews but does not change. No Feature is created for a Reference Only link (CL-003).
/// </summary>
public class WorkItemProject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public bool Writes { get; set; }

    /// <summary>Who added the link (CL-001).</summary>
    public ProjectLinkSource AddedBy { get; set; } = ProjectLinkSource.Operator;

    /// <summary>The WorkItem Init agent switched this link from Writes to Reference Only (CL-004).</summary>
    public bool ChangedByAgent { get; set; }
}

public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Architecture { get; set; } = "";
    public string? Discovery { get; set; }
    public string? Theme { get; set; }
    public string? Design { get; set; }
    public string? Standards { get; set; }
    public string? Model { get; set; }
    public string? Governance { get; set; }
    public string RemoteRepoUrl { get; set; } = "";

    /// <summary>
    /// DevCraft may merge this Project's finished Features when the service switch is also on (WI-145 R1). Off by default;
    /// only <c>PUT /api/projects/{id}/auto-merge</c> changes it.
    /// </summary>
    public bool AutoMerge { get; set; }

    /// <summary>
    /// A Project with no remote is sent to Manager only when this is on (WI-151 R15). Off by default; only
    /// <c>PUT /api/projects/{id}/sync-without-remote</c> changes it.
    /// </summary>
    public bool SyncWithoutRemote { get; set; }

    public List<Repo> Repos { get; set; } = [];
    public List<ProjectStandard> LinkedStandards { get; set; } = [];
    public List<ProjectArchitecture> LinkedArchitectures { get; set; } = [];
    public List<ProjectGovernance> LinkedGovernance { get; set; } = [];
}

public class RepoGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public bool ForPrs { get; set; }

    /// <summary>Order the operator gives the groups; "first" group means lowest order (OQ-34).</summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// The operator's manual hold (WI-143 R4.2): no allocation path assigns a copy of a locked group. Independent of
    /// leases and holders, and kept across restart and rescan.
    /// </summary>
    public bool IsLocked { get; set; }

    /// <summary>When the group was locked; the first lock time is kept when it is locked again.</summary>
    public DateTime? LockedAt { get; set; }

    /// <summary>The operator's optional reason for the hold.</summary>
    public string? LockNote { get; set; }

    public List<Repo> Repos { get; set; } = [];
}

public class Repo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid? RepoGroupId { get; set; }
    public RepoGroup? RepoGroup { get; set; }
    public string FolderName { get; set; } = "";

    /// <summary>The folder was gone at the last Repo Group rescan; the record is kept for clone-on-demand (CL-014).</summary>
    public bool Missing { get; set; }

    /// <summary>Recycling state; anything but None keeps the copy from being allocated (Spec B).</summary>
    public RepoCleanupStatus CleanupStatus { get; set; }

    /// <summary>Why the last recycle failed, with the recovery step for the operator.</summary>
    public string? CleanupError { get; set; }

    /// <summary>When the cleanup state last changed; drives the retry backoff of a failed copy.</summary>
    public DateTime? CleanupAt { get; set; }

    /// <summary>The Feature whose completion marked the copy, so recycling knows which branch to expect. No foreign key.</summary>
    public Guid? CleanupFeatureId { get; set; }
}

public class Feature
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime StartDate { get; set; } = DateTime.UtcNow;
    public DateTime? CompleteDate { get; set; }
    public FeatureStatus Status { get; set; } = FeatureStatus.Discovery;
    public string? Branch { get; set; }
    public Guid? RepoId { get; set; }
    public Repo? Repo { get; set; }
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid WorkItemId { get; set; }
    public WorkItem WorkItem { get; set; } = null!;
    public bool IsActive { get; set; }

    /// <summary>The operator pressed Run; cleared when the agent starts (SA-15).</summary>
    public bool RunRequested { get; set; }

    public string? PullRequestUrl { get; set; }

    /// <summary>When the Feature entered its current status; used for oldest-first ordering (OQ-38).</summary>
    public DateTime StatusChangedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Automatic resolution attempts (Blocked runs started by the loop) since the last operator Run or Unblock or stage
    /// transition (WI-133 R5.1). Null means none. Block and agent Unblock never reset it.
    /// </summary>
    public int? ResolutionAttempts { get; set; }

    /// <summary>When the "automatic resolution stopped" entry was last written, so it is written once per block (R5.4).</summary>
    public DateTime? ResolutionEscalatedAt { get; set; }

    /// <summary>
    /// The implementation iteration (WI-132 R3.1): 1 when the Feature first enters Implementation, plus one for each
    /// return from Approval. Null before Implementation, and for legacy Features whose history does not prove it.
    /// </summary>
    public int? Iteration { get; set; }

    /// <summary>The feature-branch commit every current review of a local-only Feature agrees on (WI-143 R8.5).</summary>
    public string? ReviewedCommit { get; set; }

    /// <summary>The recorded local merge outcome of a local-only Feature (WI-143 R10.5).</summary>
    public LocalMergeStatus LocalMergeStatus { get; set; }

    /// <summary>The base-branch commit that integrated the Feature: the merge commit, or the base tip after a manual merge.</summary>
    public string? MergeTargetCommit { get; set; }

    /// <summary>When the local merge was made or recognised.</summary>
    public DateTime? MergedAt { get; set; }

    public List<FeatureDoc> Docs { get; set; } = [];
    public List<FeatureLog> Logs { get; set; } = [];
}

public class FeatureDoc
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FeatureId { get; set; }
    public Feature Feature { get; set; } = null!;
    public FileType Type { get; set; }

    /// <summary>For an <see cref="FileType.Attachment"/>: the file's path inside its Version 1 feature folder.</summary>
    public string? FileName { get; set; }

    public string Contents { get; set; } = "";
}

public class FeatureLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FeatureId { get; set; }
    public Feature Feature { get; set; } = null!;
    public LogType Type { get; set; }
    public FeatureStatus Status { get; set; }
    public string? Content { get; set; }
    public DateTime? LogDate { get; set; } = DateTime.UtcNow;
    public string? AgentProcessId { get; set; }
    public Guid? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public Guid? ReviewAgentId { get; set; }
    public ReviewAgent? ReviewAgent { get; set; }

    /// <summary>Where the entry came from when not typed locally, for example <c>Manager</c> for remote input (D9, R33).</summary>
    public string? Origin { get; set; }

    /// <summary>
    /// Position in the Feature's log, 1..n with no gaps, unique per Feature (WI-132 R2.1). Assigned when the entry is
    /// first saved; orders the log and keys its cursors, because dates can repeat or be missing.
    /// </summary>
    public long Sequence { get; set; }

    /// <summary>The implementation iteration the entry was written in; null when unknown (WI-132 R3.2).</summary>
    public int? Iteration { get; set; }

    /// <summary>Length in UTF-16 code units of the text agents are served (neutralized for Manager input), so indexes need no body.</summary>
    public int ContentLength { get; set; }

    /// <summary>When the feedback in this entry was recorded as resolved (WI-132 R3.8); null while unresolved.</summary>
    public DateTime? ResolvedAt { get; set; }

    /// <summary>Who resolved it: <c>Operator</c>, <c>Agent</c> or <c>DevCraft</c>.</summary>
    public string? ResolvedBy { get; set; }

    /// <summary>The agent run that resolved it, when an agent did.</summary>
    public Guid? ResolvedByRunId { get; set; }

    /// <summary>How it was resolved, in the resolver's words.</summary>
    public string? ResolutionNote { get; set; }

    /// <summary>Earlier resolutions cleared by a reopen, as a JSON array, oldest first (audit trail).</summary>
    public string? ResolutionHistory { get; set; }
}

public class Person
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string? EmailAddress { get; set; }
    public string? CellPhone { get; set; }
    public string? HomePhone { get; set; }
    public string? Company { get; set; }
    public string? Division { get; set; }
    public string? Role { get; set; }
    public string? Relationship { get; set; }
    public bool Active { get; set; } = true;
    public DateTime? InactiveDate { get; set; }
}

public class SALogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime LogDate { get; set; } = DateTime.UtcNow;
    public string Contents { get; set; } = "";
    public LogContext ContextType { get; set; } = LogContext.General;
    public Guid? SummaryId { get; set; }
    public LogSummary? Summary { get; set; }

    /// <summary>Summarized in Version 1 with the source unknown (R7.11). Only the v1 import sets it; never summarized again.</summary>
    public bool LegacySummarized { get; set; }
}

public class LogSummary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime DateCreated { get; set; } = DateTime.UtcNow;
    public string Contents { get; set; } = "";
    public SummaryType SummaryType { get; set; }
    public Guid? SummaryId { get; set; }
    public LogSummary? Summary { get; set; }

    /// <summary>Earliest and latest date of the records this summary covers (R5.5).</summary>
    public DateTime? CoveredFrom { get; set; }

    public DateTime? CoveredTo { get; set; }

    /// <summary>Rolled up in Version 1 with the parent unknown (R7.11). Only the v1 import sets it; never rolled up again.</summary>
    public bool LegacySummarized { get; set; }
}

public abstract class LibraryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Content { get; set; } = "";

    /// <summary>Catalog slug, set by a library import (CL-006).</summary>
    public string? Slug { get; set; }

    /// <summary><c>bundled</c> or the normalized repository URL the item was imported from; null when entered by hand.</summary>
    public string? Source { get; set; }

    /// <summary>SHA-256 of <see cref="Content"/> at its last import; a different current hash means a local edit.</summary>
    public string? ImportedHash { get; set; }
}

public class Skill : LibraryItem;

public class Standard : LibraryItem;

public class Architecture : LibraryItem;

public class Governance : LibraryItem;

public class ProjectTemplate : LibraryItem;

public class ProjectStandard
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid StandardId { get; set; }
    public Standard Standard { get; set; } = null!;
}

public class ProjectArchitecture
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid ArchitectureId { get; set; }
    public Architecture Architecture { get; set; } = null!;
}

public class ProjectGovernance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public Guid GovernanceId { get; set; }
    public Governance Governance { get; set; } = null!;
}

public class AgentSystem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Executable { get; set; } = "";

    /// <summary>Non-interactive, full-access argument template (SA-12).</summary>
    public string Arguments { get; set; } = "";

    /// <summary>
    /// Full-access arguments for an interactive session in a console window (RT-13). Empty means the known default
    /// for the executable.
    /// </summary>
    public string InteractiveArguments { get; set; } = "";

    public string ModelArg { get; set; } = "";
    public string ThinkingLevelArg { get; set; } = "";
    public string? Version { get; set; }
    public bool Active { get; set; } = true;

    /// <summary>Absolute path found by the scan (<c>command -v</c>); launches prefer it over the bare executable (R10).</summary>
    public string? ResolvedPath { get; set; }

    public List<AgentSystemModel> Models { get; set; } = [];
    public List<AgentThinkingLevel> ThinkingLevels { get; set; } = [];
}

public class AgentSystemModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool AddedByOperator { get; set; }
    public Guid AgentSystemId { get; set; }
    public AgentSystem AgentSystem { get; set; } = null!;
}

public class AgentThinkingLevel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public bool Active { get; set; } = true;
    public bool AddedByOperator { get; set; }
    public Guid AgentSystemId { get; set; }
    public AgentSystem AgentSystem { get; set; } = null!;
}

public abstract class AgentBase
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid SystemId { get; set; }
    public AgentSystem System { get; set; } = null!;
    public Guid ModelId { get; set; }
    public AgentSystemModel Model { get; set; } = null!;
    public Guid? ThinkingLevelId { get; set; }
    public AgentThinkingLevel? ThinkingLevel { get; set; }
    public string PersonaPrompt { get; set; } = "";
    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }
}

public class Agent : AgentBase
{
    public FeatureStatus Status { get; set; }
    public bool Gated { get; set; }

    /// <summary>Step agent or Build &amp; Test agent (WI-145 R31); a Build &amp; Test agent ignores <see cref="Status"/>.</summary>
    public AgentRole Role { get; set; }

    public List<AgentSkill> Skills { get; set; } = [];
    public List<AgentGovernance> GovernanceItems { get; set; } = [];
}

public class ReviewAgent : AgentBase
{
    public bool Active { get; set; } = true;
    public List<ReviewAgentSkill> Skills { get; set; } = [];
    public List<ReviewAgentGovernance> GovernanceItems { get; set; } = [];
}

public class AgentSkill
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AgentId { get; set; }
    public Agent Agent { get; set; } = null!;
    public Guid SkillId { get; set; }
    public Skill Skill { get; set; } = null!;
}

public class AgentGovernance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AgentId { get; set; }
    public Agent Agent { get; set; } = null!;
    public Guid GovernanceId { get; set; }
    public Governance Governance { get; set; } = null!;
}

public class ReviewAgentSkill
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReviewAgentId { get; set; }
    public ReviewAgent ReviewAgent { get; set; } = null!;
    public Guid SkillId { get; set; }
    public Skill Skill { get; set; } = null!;
}

public class ReviewAgentGovernance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReviewAgentId { get; set; }
    public ReviewAgent ReviewAgent { get; set; } = null!;
    public Guid GovernanceId { get; set; }
    public Governance Governance { get; set; } = null!;
}

/// <summary>One agent run of any kind (SA-14).</summary>
public class AgentRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public AgentRunKind Kind { get; set; }
    public Guid? FeatureId { get; set; }
    public Feature? Feature { get; set; }
    public Guid? WorkItemId { get; set; }
    public WorkItem? WorkItem { get; set; }
    public Guid? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public Guid? ReviewAgentId { get; set; }
    public ReviewAgent? ReviewAgent { get; set; }
    public int? ProcessId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
    public AgentRunOutcome? Outcome { get; set; }

    /// <summary>The Feature status the run worked on.</summary>
    public FeatureStatus? Status { get; set; }

    /// <summary>For a completed Implementation run: its pull request was created or updated.</summary>
    public bool PullRequestDone { get; set; }

    /// <summary>Set when the agent reported completion or a block through the API.</summary>
    public bool Reported { get; set; }

    /// <summary>
    /// The run opened in an interactive console window (RT-12). Since 2.0.0-beta.13 every tracked run does (Spec R1.1);
    /// the flag stays for older rows and the API.
    /// </summary>
    public bool Interactive { get; set; }

    /// <summary>
    /// The operator started or is expected to watch this run (Spec R1.6): automation None, a Gated step the operator ran,
    /// or "Run Init interactively". Since WI-133 every managed Feature run has the agent timeout, attended or not; only
    /// attended WorkItem Init has none.
    /// </summary>
    public bool Attended { get; set; }

    /// <summary>UTC start time of the supervisor script (<see cref="ProcessId"/>), so a reused PID is never mistaken for it.</summary>
    public DateTime? ProcessStartedAt { get; set; }

    /// <summary>The Unix session id of the run's terminal session; null on Windows and for runs before 2.0.0-beta.13.</summary>
    public int? SessionId { get; set; }

    /// <summary>The catalog id of the terminal the run actually opened in, after any fallback.</summary>
    public string? TerminalId { get; set; }

    /// <summary>A window id or tty the terminal exposes for closing just this window, when it has one.</summary>
    public string? WindowHandle { get; set; }

    /// <summary>When DevCraft asked the session to stop; set together with <see cref="EndReason"/> (Spec R4.6).</summary>
    public DateTime? StopRequestedAt { get; set; }

    /// <summary>When DevCraft force-stopped a session that did not end within the grace period.</summary>
    public DateTime? StopForcedAt { get; set; }

    /// <summary>Why the run ended or is stopping (Spec R10).</summary>
    public AgentRunEndReason? EndReason { get; set; }

    public DateTime? ReportedAt { get; set; }

    /// <summary>The working directory the run used.</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>Kind-specific JSON captured at start; a Summary run stores its level and source ids (ANALYSIS-004).</summary>
    public string? Payload { get; set; }

    /// <summary>The Feature's implementation iteration when the run started; null when unknown (WI-132 R3.2).</summary>
    public int? Iteration { get; set; }

    /// <summary>When the run first read the Feature manifest with its run ID; such a run is validated at completion (WI-132 R4.8).</summary>
    public DateTime? ManifestRequestedAt { get; set; }

    /// <summary>When a review run's completion was first refused for unacknowledged resources (WI-132 D2).</summary>
    public DateTime? CompletionRefusedAt { get; set; }

    /// <summary>The feature-branch tip a review run reviewed, recorded when it started (WI-143 D14).</summary>
    public string? ReviewedCommit { get; set; }

    /// <summary>The verdict a review run reported for <see cref="ReviewedCommit"/> (WI-145 R6); null is never an approval.</summary>
    public ReviewVerdict? ReviewVerdict { get; set; }
}

/// <summary>
/// A Trello watcher (WI-13, WI-17): new cards in the intake list become Work Items and move to the imported list. Created
/// by the Settings wizard and never edited. Names are kept for display and error messages.
/// </summary>
public class TrelloWatcher
{
    public const int MinimumIntervalSeconds = 15;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string BoardId { get; set; } = "";
    public string BoardName { get; set; } = "";
    public string IntakeListId { get; set; } = "";
    public string IntakeListName { get; set; } = "";
    public string ImportedListId { get; set; } = "";
    public string ImportedListName { get; set; } = "";
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>Marks imported Work Items Ready, so agents start without the operator. Off by default.</summary>
    public bool AutoReady { get; set; }

    public DateTime DateCreated { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A Trello card that could not be imported because no label matched a Project (CL-008). DevCraft comments on the card
/// once; the row is deleted when the card imports.
/// </summary>
public class TrelloCardFailure
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WatcherId { get; set; }
    public string CardId { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime CommentedAt { get; set; } = DateTime.UtcNow;
}

public class SchemaInfo
{
    public int Id { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Product version and bundled-catalog hash of the last automatic library import (CL-007).</summary>
    public string? LibraryMarker { get; set; }
}
