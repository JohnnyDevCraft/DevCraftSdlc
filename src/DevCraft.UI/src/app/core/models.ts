// Shapes of the Local DevCraft API (camelCase JSON, enums as strings).

export type WorkItemSystem = 'AdHoc' | 'ADO' | 'Jira' | 'Trello' | 'CustomUrl';
export type WorkItemStatus = 'Unapproved' | 'Ready' | 'InProgress' | 'Blocked' | 'Complete' | 'Canceled';
export type FileType =
  | 'PRDossier'
  | 'Communication'
  | 'Spec'
  | 'Research'
  | 'Tasks'
  | 'Analysis'
  | 'Issues'
  | 'Results'
  | 'WorkItemDossier'
  /** Files copied from a DevCraft 1.x feature folder; several per feature, each named by fileName. */
  | 'Attachment';
export type FeatureStatus =
  | 'Discovery'
  | 'Clarification'
  | 'Research'
  | 'Planning'
  | 'Analysis'
  | 'Implementation'
  | 'Approval'
  | 'Complete'
  | 'Canceled'
  | 'Blocked';
export type LogType = 'Start' | 'Block' | 'Complete' | 'Comment';
export type LogContext = 'Meeting' | 'Project' | 'Task' | 'Interaction' | 'General' | 'Personal';
export type SummaryType = 'Daily' | 'Weekly' | 'Sprint' | 'Month' | 'Quarterly' | 'Annually';
export type AutomationLevel = 'None' | 'Gated' | 'Full';
export type AgentRunKind = 'StepAgent' | 'WorkInit' | 'Import' | 'Review' | 'Blocked' | 'BuildTest';

/** What an agent under Step agents is for (WI-145 R32). */
export type AgentRole = 'Step' | 'BuildTest';
export type AgentRunOutcome = 'Completed' | 'Blocked' | 'Failed' | 'TimedOut' | 'Released' | 'Canceled';

export const WORK_ITEM_SYSTEMS: WorkItemSystem[] = ['AdHoc', 'ADO', 'Jira', 'Trello', 'CustomUrl'];
export const AUTOMATION_LEVELS: AutomationLevel[] = ['None', 'Gated', 'Full'];
export const FILE_TYPES: FileType[] = [
  'WorkItemDossier',
  'PRDossier',
  'Communication',
  'Spec',
  'Research',
  'Tasks',
  'Analysis',
  'Issues',
  'Results',
];
/** Tab labels for document types whose name is not readable as is. */
export const FILE_TYPE_LABELS: Partial<Record<FileType, string>> = { WorkItemDossier: 'Work Item Dossier' };
/** Document types the service writes; the UI shows them read-only. */
export const READ_ONLY_FILE_TYPES: FileType[] = ['WorkItemDossier', 'Attachment'];

/** Trackers a Work Item can be imported from by URL. */
export type ImportSystem = 'ADO' | 'Jira' | 'Trello';
export const IMPORT_SYSTEMS: ImportSystem[] = ['ADO', 'Jira', 'Trello'];
export const LOG_CONTEXTS: LogContext[] = ['Meeting', 'Project', 'Task', 'Interaction', 'General', 'Personal'];
export const SUMMARY_TYPES: SummaryType[] = ['Daily', 'Weekly', 'Sprint', 'Month', 'Quarterly', 'Annually'];

/** Board columns in lifecycle order (Blocked last among the open ones), then the closed ones. */
export const OPEN_COLUMNS: FeatureStatus[] = [
  'Discovery',
  'Clarification',
  'Research',
  'Planning',
  'Analysis',
  'Implementation',
  'Approval',
  'Blocked',
];
export const CLOSED_COLUMNS: FeatureStatus[] = ['Complete', 'Canceled'];

/** Statuses a step agent can work on. */
export const AGENT_STATUSES: FeatureStatus[] = [
  'Discovery',
  'Clarification',
  'Research',
  'Planning',
  'Analysis',
  'Implementation',
  'Approval',
  'Blocked',
];

export interface Connection {
  baseUrl: string;
  token: string;
}

export interface FeatureCard {
  id: string;
  name: string;
  status: FeatureStatus;
  branch: string | null;
  isActive: boolean;
  runRequested: boolean;
  pullRequestUrl: string | null;
  statusChangedAt: string;
  startDate: string;
  completeDate: string | null;
  project: { id: string; name: string };
  workItem: {
    id: string;
    number: number;
    name: string;
    automationLevel: AutomationLevel;
    titleId: string;
    externalUrl: string | null;
  };
  workingCopy: string | null;
  waitingForOperator: boolean;
  waitingForCopy: boolean;
  noAgent: boolean;
  waitingForSlot: boolean;
  repoGroup: string | null;
  /** Why a blocked Feature is not moving; null when it is not blocked (WI-133 R5.7). */
  blockedReason?: BlockedReason | null;
  /** The Feature's repository has no remote (WI-143 R6); older services omit it. */
  localOnly?: boolean;
  /** Merge Locally is offered (WI-143 R9.2); older services omit it. */
  canMergeLocally?: boolean;
  mergeLocallyReason?: string | null;
  localMergeStatus?: LocalMergeStatus;
  /** The automatic merge status in Approval and after a merge (WI-145 R6); older services omit it. */
  autoMerge?: AutoMerge | null;
}

/** The server's automatic merge status: `reason` and `state` are shown unchanged. */
export interface AutoMerge {
  status: string;
  reason: string | null;
  on: boolean;
  state: string;
}

export interface AutoMergeReason {
  code: string;
  text: string;
}

export type LocalMergeStatus = 'None' | 'Merged' | 'MergedManually' | 'Failed';

/** A copy Open in VS Code / Open in Terminal can open for a Feature (WI-143 R2.2). */
export interface LaunchCopy {
  repoId: string;
  project: string;
  path: string;
  own: boolean;
  exists: boolean;
}

export interface LaunchAvailability {
  enabled: boolean;
  app?: string | null;
  reason?: string | null;
}

/** Merge Locally's request (WI-143 R10.2). */
export interface MergeLocallyRequest {
  confirmed: boolean;
  expectedCommit?: string;
}

/** What a confirmed Merge Locally would do. */
export interface MergeLocallyPreview {
  repository: string;
  featureBranch: string;
  baseBranch: string;
  reviewedCommit: string | null;
  tip: string;
  method: string;
  completesFeature: boolean;
}

export type MergeLocallyOutcome = 'Preview' | 'Refused' | 'Merged' | 'MergedManually' | 'Failed';

export interface MergeLocallyResponse {
  ok: boolean;
  outcome: MergeLocallyOutcome;
  message: string;
  warning?: string | null;
  error?: string | null;
  preview?: MergeLocallyPreview | null;
  conflicts?: string[];
}

/** GET /api/features/{id}/launch-targets: the single source of launch copies and enabled flags (A3). */
export interface LaunchTargets {
  featureId: string;
  copies: LaunchCopy[];
  vsCode: LaunchAvailability;
  terminal: LaunchAvailability;
}

export type LaunchTarget = 'vscode' | 'terminal';

export interface LaunchRequest {
  target: LaunchTarget;
  featureId?: string;
  repoId?: string;
}

export type BlockedReason =
  | 'WaitingForRun'
  | 'RunQueued'
  | 'NoBlockedAgent'
  | 'LimitReached'
  | 'Quarantined'
  | 'ResolverRunning'
  | 'AwaitingOperator';

/** The card text for each blocked reason and what the operator can do about it. */
export const blockedReasonText: Record<BlockedReason, { label: string; action: string }> = {
  WaitingForRun: { label: 'Blocked: waiting for Run', action: 'Press Run to start the Blocked agent, or answer in the Feature log and Unblock.' },
  RunQueued: { label: 'Blocked: resolver queued', action: 'The Blocked agent starts when a slot or working copy is free.' },
  NoBlockedAgent: { label: 'Blocked: no Blocked agent', action: 'Answer in the Feature log and Unblock, or add a Blocked agent.' },
  LimitReached: { label: 'Blocked: resolution limit reached', action: 'Answer in the Feature log, then Unblock, or press Run to allow another attempt.' },
  Quarantined: { label: 'Blocked: copy quarantined', action: 'Clean the working copy, or answer in the Feature log and Unblock.' },
  ResolverRunning: { label: 'Blocked: resolver running', action: 'The Blocked agent is working on the block.' },
  AwaitingOperator: { label: 'Blocked: awaiting operator', action: 'Read the Feature log, answer there, then Unblock, or press Run to try again.' },
};

export interface BoardColumn {
  status: FeatureStatus;
  cards: FeatureCard[];
}

export interface BoardResponse {
  columns: BoardColumn[];
  report: { at: string; dirtyCopies: unknown; errors: unknown } | null;
}

/** What saving a Feature document returns (WI-132 R5.3): never the contents. */
export interface DocSaved {
  id: string;
  type: FileType;
  contentLength: number;
  revision: string;
}

export interface FeatureDoc {
  id: string;
  type: FileType;
  /** Set for attachments (a path relative to the old feature folder, e.g. notes/device-checklist.md). */
  fileName: string | null;
  contents: string;
}

export interface FeatureLogEntry {
  id: string;
  type: LogType;
  status: FeatureStatus;
  content: string | null;
  logDate: string | null;
  agentProcessId: string | null;
  author: string;
  agentId: string | null;
  reviewAgentId: string | null;
  /** 'Manager' for input queued on DevCraft Manager (author reads "Manager (remote)"); null for local input (WI-128 R33). */
  origin: string | null;
  /** The implementation iteration the entry was written in; null before Implementation or when unknown (WI-132). */
  iteration?: number | null;
  /** Set when the entry has been handled; 'Operator', 'Agent' or 'DevCraft' resolved it (WI-132 R3.8). */
  resolvedAt?: string | null;
  resolvedBy?: string | null;
  resolutionNote?: string | null;
}

export interface AgentRun {
  id: string;
  kind: AgentRunKind;
  featureId: string | null;
  workItemId: string | null;
  agentId: string | null;
  reviewAgentId: string | null;
  processId: number | null;
  startedAt: string;
  endedAt: string | null;
  outcome: AgentRunOutcome | null;
  status: FeatureStatus | null;
  pullRequestDone: boolean;
  reported: boolean;
  reportedAt: string | null;
  workingDirectory: string | null;
}

export interface FeatureDetail {
  card: FeatureCard;
  /** No working copy yet and the Work Item's Init plan waits for a repo group (WI-4 R4.1). */
  waitingForRepoGroup?: boolean;
  description: string;
  docs: FeatureDoc[];
  logs: FeatureLogEntry[];
  runs: AgentRun[];
  /** Every reason of the automatic merge status, most important first (WI-145 R7). */
  autoMergeReasons?: AutoMergeReason[] | null;
  /** The latest Build & Test run of a local-only Feature (WI-145 R34, R42). */
  validation?: Validation | null;
}

/** A command a Build & Test agent chose and DevCraft ran. */
export interface ValidationCommand {
  id: string;
  kind: 'build' | 'test';
  command: string;
  status: 'running' | 'exited' | 'timedOut' | 'canceled';
  exitCode: number | null;
  durationSeconds: number;
  logPath: string | null;
  logAvailable: boolean;
}

export interface Validation {
  head: string;
  baseBranch: string;
  baseCommit: string;
  /** DevCraft's decision; null while the run is open. */
  passed: boolean | null;
  reason: string | null;
  /** Counts the agent reported; DevCraft did not check them. */
  testsPassed: number | null;
  testsFailed: number | null;
  commands: ValidationCommand[];
}

export interface ImageUploadResult {
  path: string;
  markdown: string;
}

export interface WorkItemSummary {
  id: string;
  number: number;
  displayNumber: string;
  titleId: string;
  name: string;
  system: WorkItemSystem;
  externalId: string | null;
  externalUrl: string | null;
  status: WorkItemStatus;
  automationLevel: AutomationLevel;
  dateCreated: string;
  dateCompleted: string | null;
  lastError: string | null;
  featureCount: number;
  /** Open agent runs on the Work Item and its Features (CL-006). */
  activeRunCount?: number;
  activeRunLabel?: string | null;
}

export interface WorkItemDetail extends Omit<WorkItemSummary, 'featureCount'> {
  description: string | null;
  repoSteps: string | null;
  acceptanceCriteria: string | null;
  dossier: string | null;
  waitingForRepoGroup: boolean;
  /** When the last error was raised (UTC); send it back unchanged to dismiss it. Null for errors from before schema 7. */
  lastErrorAt?: string | null;
  /** The operator dismissed the current error (WI-4 R2.4). */
  lastErrorDismissed?: boolean;
  /** A WorkItem Init run is open; the Project list is locked (ANALYSIS-005). */
  initRunning?: boolean;
  /** The last WorkItem Init run failed; it can be rerun interactively. */
  initFailure?: { runId: string; authRequired: boolean; interactive: boolean } | null;
  activeRunLabel?: string | null;
  activeRuns?: { id: string; kind: string; startedAt: string; featureId: string | null; featureName: string | null }[];
  /** Why the Work Item waits for a Repo Group, from the last automation pass (AFC-6). */
  waitReasons?: WaitReason[];
  projects: WorkItemProjectLink[];
  features: {
    id: string;
    name: string;
    status: FeatureStatus;
    branch: string | null;
    pullRequestUrl: string | null;
    project: string;
    workingCopy: string | null;
    /** The repo group of the Feature's working copy; null when it has none (WI-4 R4.3). */
    repoGroup: string | null;
    /** An agent run is open on this Feature (CL-006). */
    running?: boolean;
    /** The card's run fields, from the same rule (WI-143 D13); older services omit them. */
    isActive?: boolean;
    waitingForOperator?: boolean;
    runRequested?: boolean;
    localOnly?: boolean;
    canMergeLocally?: boolean;
    mergeLocallyReason?: string | null;
    localMergeStatus?: LocalMergeStatus;
  }[];
}

export interface WaitReason {
  projectId: string;
  projectName: string;
  groupName: string;
  path: string | null;
  reason:
    | 'Occupied'
    | 'Dirty'
    | 'OffBaseBranch'
    | 'NoCopyInGroup'
    | 'CloneFailed'
    | 'PathNotRooted'
    | 'Missing'
    | 'CleanupPending'
    | 'CleanupFailed'
    | 'GroupLocked';
  message: string;
}

/** One entry of a Work Item's Project list (CL-001): Writes, or Reference Only when `writes` is false. */
export interface WorkItemProjectLink {
  projectId: string;
  name: string;
  writes: boolean;
  addedBy?: 'Operator' | 'Agent';
  changedByAgent?: boolean;
}

export interface WorkItemRequest {
  name: string;
  description?: string | null;
  repoSteps?: string | null;
  acceptanceCriteria?: string | null;
  system?: WorkItemSystem;
  externalId?: string | null;
  externalUrl?: string | null;
  automationLevel?: AutomationLevel;
  dossier?: string | null;
  projects?: { projectId: string; writes: boolean }[];
  confirmProjects?: boolean;
}

export interface Project {
  id: string;
  name: string;
  description: string | null;
  architecture: string;
  discovery: string | null;
  theme: string | null;
  design: string | null;
  standards: string | null;
  model: string | null;
  governance: string | null;
  remoteRepoUrl: string;
  /** Changed only by its own call (WI-145 R1); older services omit it. */
  autoMerge?: boolean;
  /** WI-151 R15: send this Project to Manager even with no remote. Changed only by its own endpoint. */
  syncWithoutRemote?: boolean;
}

export interface ProjectLinks {
  standardIds: string[];
  architectureIds: string[];
  governanceIds: string[];
}

export interface RepoGroup {
  id: string;
  name: string;
  path: string;
  forPrs: boolean;
  sortOrder: number;
  /** A manual hold: no new assignment while locked (WI-143 R4); older services omit it. */
  isLocked?: boolean;
  lockedAt?: string | null;
  lockNote?: string | null;
}

/** Whether a copy waits to be, or failed to be, returned to its base branch (WI-6 Spec B). */
export type RepoCleanupStatus = 'None' | 'Pending' | 'Failed';

/** How a Work Item holds a working copy: writes it, reads it (Reference Only), or reviews in it. */
export type CopyHolderKind = 'Writes' | 'ReadOnly' | 'Review';

export interface CopyHolder {
  repoId: string;
  kind: CopyHolderKind;
  workItemId: string;
  number: number;
  title: string;
  featureId: string | null;
  featureName: string | null;
  status: FeatureStatus | null;
  /** The branch DevCraft assigned the Feature; compare with the copy's live branch. */
  branch: string | null;
  isActive: boolean;
  runId: string | null;
}

export type RepoAvailabilityState = 'Available' | 'Held' | 'Reserved' | 'Reviewing' | 'Blocked';

/** One working copy in the group detail view, with live Git state (WI-6 Req 21). */
export interface RepoDetailRow {
  repoId: string;
  projectId: string;
  projectName: string;
  folderName: string;
  path: string;
  branch: string | null;
  detached: boolean;
  baseBranch: string | null;
  dirty: boolean;
  dirtyCount: number;
  missing: boolean;
  upstream: string | null;
  /** Measured against the upstream as of the last fetch. */
  ahead: number;
  behind: number;
  unpushed: number;
  cleanupStatus: RepoCleanupStatus;
  cleanupError: string | null;
  cleanupAt: string | null;
  availability: RepoAvailabilityState;
  blockedReason: string | null;
  holders: CopyHolder[];
  /** The copy's Git state could not be read; the rest of the row is partial. */
  error: string | null;
}

export interface RepoGroupDetails {
  id: string;
  name: string;
  path: string;
  forPrs: boolean;
  sortOrder: number;
  repos: RepoDetailRow[];
  /** Lock state, separate from copy availability (WI-143 R4.4). */
  locked?: boolean;
  lockedAt?: string | null;
  lockNote?: string | null;
  /** "Locked" or "Locked (in use by WI-n)". */
  lockLabel?: string | null;
}

/** What Reset Repository would do (WI-6 Req 15): blockers carry recovery steps, effects describe held work. */
export interface RepoResetPreview {
  repoId: string;
  path: string;
  branch: string | null;
  detached: boolean;
  baseBranch: string;
  dirtyCount: number;
  unpushedCount: number;
  upstream: string | null;
  ahead: number;
  behind: number;
  cleanupStatus: RepoCleanupStatus;
  cleanupError: string | null;
  holders: CopyHolder[];
  blockers: string[];
  effects: string[];
  error: string | null;
}

/** Where an Implementation Feature can be moved by hand (WI-6 Req 23). */
export type FeatureMoveTarget = 'Approval' | 'Complete';

export interface Repo {
  id: string;
  projectId: string;
  repoGroupId: string | null;
  folderName: string;
  /** The folder was gone at the last rescan; kept for clone-on-demand. */
  missing?: boolean;
}

export type LibraryKind = 'skills' | 'standards' | 'architectures' | 'governance' | 'templates';
export const LIBRARY_KINDS: LibraryKind[] = ['skills', 'standards', 'architectures', 'governance', 'templates'];

export interface LibraryItem {
  id: string;
  name: string;
  content: string;
}

export interface Person {
  id: string;
  firstName: string;
  lastName: string;
  emailAddress: string | null;
  cellPhone: string | null;
  homePhone: string | null;
  company: string | null;
  division: string | null;
  role: string | null;
  relationship: string | null;
  active: boolean;
  inactiveDate: string | null;
}

export interface SALogEntry {
  id: string;
  logDate: string;
  contents: string;
  contextType: LogContext;
  summaryId: string | null;
  /** Summarized in DevCraft Version 1 (source unknown); never summarized again. */
  legacySummarized: boolean;
}

export interface LogSummary {
  id: string;
  dateCreated: string;
  contents: string;
  summaryType: SummaryType;
  summaryId: string | null;
  /** Rolled up in DevCraft Version 1 (source unknown); never summarized again. */
  legacySummarized: boolean;
  coveredFrom?: string | null;
  coveredTo?: string | null;
}

export interface NamedValue {
  id: string;
  name: string;
  value: string;
  active: boolean;
  addedByOperator: boolean;
}

export interface AgentSystem {
  id: string;
  name: string;
  executable: string;
  arguments: string;
  /** Arguments for an interactive console session; empty means the known default for the executable. */
  interactiveArguments: string;
  modelArg: string;
  thinkingLevelArg: string;
  version: string | null;
  active: boolean;
  /** Absolute path found by the last scan. */
  resolvedPath?: string | null;
  models: NamedValue[];
  thinkingLevels: NamedValue[];
}

export interface AgentDescription {
  id: string;
  name: string;
  systemId: string;
  system: string;
  modelId: string;
  model: string;
  thinkingLevelId: string | null;
  thinkingLevel: string | null;
  personaPrompt: string;
  projectId: string | null;
  project: string | null;
  status: FeatureStatus | null;
  gated: boolean | null;
  active: boolean | null;
  role?: AgentRole | null;
}

export interface AgentListEntry {
  agent: AgentDescription;
  links: { skillIds: string[]; governanceIds: string[] };
}

export interface AgentRequest {
  name: string;
  systemId: string;
  modelId: string;
  thinkingLevelId: string | null;
  personaPrompt: string;
  projectId: string | null;
  status?: FeatureStatus | null;
  gated: boolean;
  active?: boolean | null;
  role?: AgentRole | null;
  skillIds: string[];
  governanceIds: string[];
}

/** System name plus model and thinking level values, as stored in AppConfig.json. */
export interface AgentChoiceSetting {
  system: string;
  model: string;
  thinkingLevel: string;
}

export type SituationScale = 'weeks' | 'sprint' | string;

export interface AppConfig {
  dataFolder: string;
  database: { provider: 'Sqlite' | 'SqlServer' | 'MySql'; connectionString: string };
  api: { port: number };
  automation: { maxConcurrentAgents: number; agentTimeoutMinutes: number; loopIntervalSeconds: number; maxBlockResolutionAttempts?: number; autoMergeEnabled?: boolean };
  builtInAgents: AgentChoiceSetting;
  git: { branchTemplate: string; branchVariables: Record<string, string>; baseBranch: string };
  shell: { executable: string };
  situation: { enabled: boolean; scale: SituationScale; summaryAgent?: AgentChoiceSetting };
  logging?: { retentionDays: number; maxFileSizeMb: number; minimumLevel: string };
  terminal?: { default: string };
  /** Open in VS Code's install (WI-143 R1.5); empty id means the first install found. */
  editor?: { vsCode: { id: string; path: string } };
  assist?: { lastAgent: AgentChoiceSetting };
  announce?: { enabled: boolean };
  featureTypes: string[];
  [extra: string]: unknown;
}

/** Speech availability (WI-140 R7.4). Verified means the last playback finished without error, never that it was heard. */
export type AnnounceAvailability = 'Unavailable' | 'Detected' | 'Verified';

/** GET /api/announce/status (WI-140 R9.2). */
export interface AnnounceStatus {
  enabled: boolean;
  backend: string;
  availability: AnnounceAvailability;
  reason: string | null;
  guidance: string | null;
  lastResult: string | null;
  lastError: string | null;
}

/** GET /api/trello/connection. The key and token never leave the service. */
export interface TrelloConnectionStatus {
  hasApiKey: boolean;
  connected: boolean;
  username: string | null;
  error: string | null;
}

export interface TrelloBoard {
  id: string;
  name: string;
}

export interface TrelloList {
  id: string;
  name: string;
}

export interface TrelloWatcherRequest {
  boardId: string;
  intakeListId: string;
  importedListId: string;
  intervalSeconds: number;
  autoReady: boolean;
}

/** A Trello watcher as the service shows it, with its live run status. */
export interface TrelloWatcherView {
  id: string;
  boardId: string;
  boardName: string;
  intakeListId: string;
  intakeListName: string;
  importedListId: string;
  importedListName: string;
  intervalSeconds: number;
  autoReady: boolean;
  dateCreated: string;
  lastRun: string | null;
  lastImported: number;
  totalImported: number;
  lastError: string | null;
  /** Cards left in the intake list because no label names a Project (CL-008). */
  failedCards?: number;
}

export type LibraryImportKind = 'skills' | 'standards' | 'architectures' | 'templates' | 'governance';

export interface LibraryImportResult {
  profileFolder: string;
  added: number;
  skipped: number;
  kinds: { kind: LibraryImportKind; added: number; skipped: number }[];
  errors: string[];
}

export interface ProjectImportResult {
  profileFolder: string;
  projectsAdded: number;
  groupsAdded: number;
  reposAdded: number;
  featuresAdded: number;
  featuresSkipped: number;
  workItemsAdded: number;
  documentsAdded: number;
  attachmentsAdded: number;
  binaryFilesSkipped: number;
  notes: string[];
  errors: string[];
}

export interface SituationImportResult {
  profileFolder: string;
  scale: string;
  peopleAdded: number;
  logEntriesAdded: number;
  summariesAdded: number;
  skipped: number;
  /** records marked legacySummarized (summarized in Version 1, source unknown) */
  markedLegacy: number;
  alreadyRolledUp: number;
  alreadyRolledUpRecords: string[];
  derivedIds: number;
  /** summaries no level of the scale rolls up */
  orphanSummaries: number;
  /** top-level (terminal) summaries */
  topLevelSummaries: number;
  errors: string[];
}

export interface ImportUrlRequest {
  system: ImportSystem;
  url: string;
  agentSystemId: string;
  modelId: string;
  thinkingLevelId: string | null;
}

export interface ImportUrlResult {
  workItemId: string;
  runId: string;
}

export type ServiceState = 'NotInstalled' | 'Stopped' | 'Running';
export type ServiceVerb = 'install' | 'uninstall' | 'start' | 'stop' | 'status';

export interface ServiceResult {
  ok?: boolean;
  error?: string | null;
  state?: ServiceState;
  /** Leftover service processes the command found. One that is still running is also named in `error`. */
  swept?: { pid: number; outcome: string }[];
  note?: string | null;
}

/** The bridge the Electron preload exposes as window.devcraft. */
export interface DevCraftBridge {
  getConnection(): Promise<Connection>;
  serviceControl(verb: ServiceVerb): Promise<ServiceResult>;
  /** Opens the native folder chooser; resolves to the chosen folder, or null when cancelled. */
  chooseFolder(defaultPath?: string): Promise<string | null>;
  /** Writes text to the system clipboard through the main process (fallback for navigator.clipboard). */
  writeClipboard?(text: string): Promise<void>;
}

declare global {
  interface Window {
    devcraft?: DevCraftBridge;
  }
}

// ---- service log (R6) ------------------------------------------------------------------------------------------

export type ServiceLogLevel = 'Trace' | 'Debug' | 'Information' | 'Warning' | 'Error' | 'Critical';

export interface AgentLogDetails {
  shell: string;
  command: string;
  resolvedPath?: string | null;
  workingDirectory: string;
  childPath?: string | null;
  exitCode?: number | null;
  timedOut: boolean;
  output: string;
  runLog?: string | null;
}

export interface ServiceLogEntry {
  id: string;
  start: string;
  end?: string | null;
  level: ServiceLogLevel;
  category: string;
  action: string;
  message: string;
  exception?: string | null;
  relatedIds?: Record<string, string> | null;
  agent?: AgentLogDetails | null;
}

export interface ServiceLogPage {
  total: number;
  page: number;
  pageSize: number;
  items: ServiceLogEntry[];
}

export interface ServiceLogQuery {
  date?: string;
  from?: string;
  to?: string;
  level?: ServiceLogLevel | '';
  contains?: string;
  sort?: 'start' | 'end' | 'level';
  desc?: boolean;
  page?: number;
  pageSize?: number;
}

export interface AgentScanResult {
  found: string[];
  missing: string[];
}

// ---- library import from a GitHub repository (R3) ----------------------------------------------------------------

export type LibraryImportOutcome = 'Added' | 'Updated' | 'Unchanged' | 'LocallyModified' | 'Failed';

export interface LibraryRepoImportKind {
  kind: LibraryImportKind;
  added: number;
  updated: number;
  unchanged: number;
  locallyModified: number;
  failed: number;
}

export interface LibraryRepoImportReport {
  source: string;
  fromCatalog: boolean;
  added: number;
  updated: number;
  unchanged: number;
  locallyModified: number;
  failed: number;
  kinds: LibraryRepoImportKind[];
  items: { kind: LibraryImportKind; name: string; slug: string; outcome: LibraryImportOutcome; reason?: string | null }[];
}

// ---- Repo Group scan (R7) ----------------------------------------------------------------------------------------

export interface RepoScanReport {
  groupId: string;
  path: string;
  addedRepos: string[];
  linkedRepos: string[];
  createdProjects: string[];
  localOnlyRepos: string[];
  missing: string[];
  skipped: string[];
  notes: string[];
  added: number;
  linked: number;
  projectsCreated: number;
  localOnly: number;
  existing: number;
  /** Project remotes the scan filled or cleaned of credentials (WI-151 R7); URLs are masked. */
  remoteUpdates?: RepoScanRemoteEntry[];
  /** Project remotes kept because the copies report another repository (WI-151 R3, R7). */
  remoteConflicts?: RepoScanRemoteEntry[];
}

export interface RepoScanRemoteEntry {
  project: string;
  kind: string;
  oldValue: string;
  newValue: string;
  note: string;
}

// ---- Situation summaries (R5) -----------------------------------------------------------------------------------

export interface SummarizeResult {
  runId?: string;
  level: SummaryType;
  sources?: number;
  nothing?: boolean;
}

/** The summary levels of a scale, lowest first; anything but 'sprint' is the weeks scale. */
export function scaleLevels(scale: SituationScale | null | undefined): SummaryType[] {
  return String(scale ?? '').trim().toLowerCase() === 'sprint' ? ['Sprint', 'Quarterly', 'Annually'] : ['Weekly', 'Month', 'Quarterly', 'Annually'];
}

// ---- Default terminal (R12) -------------------------------------------------------------------------------------

/** How DevCraft can close a terminal's window when a run ends (beta.13). */
export type TerminalClose = 'OnExit' | 'ByHandle' | 'Limited';

export interface TerminalInfo {
  id: string;
  name: string;
  available: boolean;
  close?: TerminalClose;
  /** Whether Open in Terminal can use it (WI-143 R1.3); older services omit it. */
  folderSupported?: boolean;
  /** Why Open in Terminal cannot use it. */
  message?: string | null;
}

/** One VS Code install, or a saved one no longer found (WI-143 R1.7). */
export interface EditorItem {
  id: string;
  name: string;
  path: string;
  available: boolean;
  supported: boolean;
  message: string | null;
}

export interface EditorsResponse {
  selected: string;
  items: EditorItem[];
  message: string | null;
}

export interface TerminalsResponse {
  platform: 'MacOS' | 'Linux' | 'Windows';
  default: string | null;
  selected: string;
  terminals: TerminalInfo[];
}

// ---- AI Assistance (R11) -----------------------------------------------------------------------------------------

export type AssistTargetType = 'Project' | 'Repo' | 'WorkItem' | 'Feature' | 'Situation' | 'LogEntry' | 'Summary' | 'Person';

export interface AssistLaunchRequest {
  targetType: AssistTargetType;
  targetId: string | null;
  agentSystem: string;
  model: string;
  thinkingLevel: string;
  question: string;
}

/** Desktop Agent Instructions, and how to connect the DevCraft MCP server. */
export interface AgentInstructions {
  text: string;
  mcp?: { command: string; arguments: string[]; json: string; codexToml: string };
}

// ---- DevCraft Manager (WI-128) ------------------------------------------------------------------------------------

/** GET /api/manager/settings. effectiveOrigin is defaultOrigin while useDefaultOrigin is on, else customOrigin. */
export interface ManagerSettings {
  useDefaultOrigin: boolean;
  defaultOrigin: string;
  customOrigin: string | null;
  effectiveOrigin: string;
  clientIdOverride: string | null;
  intervalSeconds: number;
  directivesEnabled: boolean;
  installationKey: string;
  installationName: string;
  updatedAt: string;
}

/** PUT /api/manager/settings. A missing or null field keeps the saved value; an empty string clears a text field. */
export interface ManagerSettingsRequest {
  useDefaultOrigin?: boolean | null;
  customOrigin?: string | null;
  clientIdOverride?: string | null;
  intervalSeconds?: number | null;
  directivesEnabled?: boolean | null;
  installationName?: string | null;
}

export interface ManagerSettingsSaveResponse {
  ok: boolean;
  /** The effective origin changed: the old connection was reset and Connect is needed again (R3). */
  originChanged: boolean;
  settings: ManagerSettings;
}

export type ManagerConnectionStatus =
  | 'NotConnected'
  | 'Connecting'
  | 'Connected'
  | 'ReconnectRequired'
  | 'Disconnected'
  | 'Disabled'
  | 'Error';

/** A local record the sync holds back, and why (R25a). */
export interface ManagerHeldRecord {
  entityType: string;
  sourceId: string;
  reason: string;
  /** The record's name as the operator knows it; null when it has none. */
  displayName?: string | null;
}

/** GET /api/manager/status: stored values only, never a secret; lastError is redacted (R6, R18). */
export interface ManagerStatus {
  status: ManagerConnectionStatus;
  account: string | null;
  installationName: string;
  installationKey: string;
  effectiveOrigin: string;
  useDefaultOrigin: boolean;
  lastPushAt: string | null;
  lastPullAt: string | null;
  nextAttemptAt: string | null;
  pendingDirectiveCount: number;
  heldRecords: ManagerHeldRecord[];
  heldRecordCount: number;
  lastError: string | null;
  lastErrorAt: string | null;
  capabilities: string[];
  capabilityWarning: string | null;
  directivesEnabled: boolean;
  serverDirectivesEnabled: boolean;
  /** True when the effective origin is not the default DevCraft Manager (security review finding 2). */
  isCustomOrigin: boolean;
  /** WI-151 TASK-101: the last cycle's outcome; Partial means connected but something was held, paused or unprocessed. Older services omit these. */
  lastCycleOutcome?: ManagerCycleOutcome;
  lastCycleAt?: string | null;
  lastCycleReason?: string | null;
  excludedRecordCount?: number;
}

export type ManagerCycleOutcome = 'None' | 'Complete' | 'Partial' | 'Failed';

export type ManagerHoldKind = 'None' | 'Validator' | 'Dependency' | 'Rejected' | 'TooLarge' | 'ServerError' | 'NeedsManagerUpgrade';

/** One record of GET /api/manager/held (WI-151 TASK-104); the reason is redacted and names never carry content. */
export interface ManagerHeldItem {
  entityType: string;
  sourceId: string;
  displayName: string | null;
  projectId: string | null;
  projectName: string | null;
  reason: string;
  holdKind: ManagerHoldKind;
  holdAttempts: number;
  nextAttemptAt: string | null;
}

export interface ManagerHeldPage {
  items: ManagerHeldItem[];
  nextCursor: string | null;
  /** Null when a Project, reason or text filter is used. */
  total: number | null;
}

export interface ManagerHeldQuery {
  type?: string;
  projectId?: string;
  reason?: string;
  kind?: ManagerHoldKind;
  text?: string;
  cursor?: string;
  pageSize?: number;
}

export interface ManagerCompletenessRow {
  entityType: string | null;
  projectId: string | null;
  name: string | null;
  acknowledged: number;
  pending: number;
  held: number;
  excluded: number;
}

export interface ManagerCompleteness {
  types: ManagerCompletenessRow[];
  projects: ManagerCompletenessRow[];
}

export interface ManagerRecordRef {
  entityType: string;
  sourceId: string;
}

export interface ManagerHeldRetryRequest {
  scope: 'Record' | 'Project' | 'All';
  entityType?: string;
  sourceId?: string;
  projectId?: string;
}

export interface ManagerResendRequest {
  records?: ManagerRecordRef[];
  projectId?: string;
  entityType?: string;
}

export interface ManagerActionCount {
  ok: boolean;
  changed: number;
}

export interface ManagerResendCandidates {
  available: boolean;
  reason: string | null;
  candidates: ManagerRecordRef[];
}

export interface ManagerDisconnectResponse {
  ok: boolean;
  managerNotified: boolean;
  warning: string | null;
}
