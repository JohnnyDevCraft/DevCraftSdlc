import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ConnectionService } from './connection.service';
import {
  AgentInstructions,
  AgentListEntry,
  AgentRequest,
  AgentScanResult,
  AgentSystem,
  AnnounceStatus,
  AppConfig,
  BoardResponse,
  DocSaved,
  FeatureCard,
  FeatureDetail,
  FeatureDoc,
  FileType,
  ImageUploadResult,
  ImportUrlRequest,
  ImportUrlResult,
  LibraryImportResult,
  LibraryKind,
  LibraryRepoImportReport,
  ManagerDisconnectResponse,
  ManagerSettings,
  ManagerSettingsRequest,
  ManagerSettingsSaveResponse,
  ManagerStatus,
  ManagerActionCount,
  ManagerCompleteness,
  ManagerHeldPage,
  ManagerHeldQuery,
  ManagerHeldRetryRequest,
  ManagerResendCandidates,
  ManagerResendRequest,
  ProjectImportResult,
  ProjectLinks,
  FeatureMoveTarget,
  RepoGroup,
  RepoGroupDetails,
  RepoResetPreview,
  RepoScanReport,
  SummarizeResult,
  SummaryType,
  TerminalsResponse,
  LaunchRequest,
  LaunchTargets,
  MergeLocallyRequest,
  MergeLocallyResponse,
  EditorsResponse,
  AssistLaunchRequest,
  ServiceLogPage,
  ServiceLogQuery,
  SituationImportResult,
  TrelloBoard,
  TrelloConnectionStatus,
  TrelloList,
  TrelloWatcherRequest,
  TrelloWatcherView,
  WorkItemDetail,
  WorkItemRequest,
  WorkItemSummary,
} from './models';

/** An API failure. A 409 rule violation carries `error` or `warning` from the service. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly error: string | null,
    readonly warning: string | null,
    /** The parsed response body, for answers that carry more than a sentence (Merge Locally's preview). */
    readonly body: Record<string, unknown> = {},
  ) {
    super(warning ?? error ?? `Request failed (${status}).`);
    this.name = 'ApiError';
  }
}

export function errorMessage(e: unknown): string {
  if (e instanceof ApiError) {
    return e.message;
  }
  if (e instanceof Error) {
    return e.message;
  }
  return String(e);
}

type Method = 'GET' | 'POST' | 'PUT' | 'DELETE';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly connection = inject(ConnectionService);

  // ---- generic -------------------------------------------------------------------------------------------------

  async request<T>(method: Method, path: string, body?: unknown, responseType: 'json' | 'text' = 'json'): Promise<T> {
    const { baseUrl, token } = await this.connection.get();
    let headers = new HttpHeaders();
    if (token && path !== '/api/health') {
      headers = headers.set('Authorization', `Bearer ${token}`);
    }
    try {
      return (await firstValueFrom(
        this.http.request(method, `${baseUrl}${path}`, { body, headers, responseType: responseType as 'json' }),
      )) as T;
    } catch (e) {
      throw toApiError(e);
    }
  }

  get<T>(path: string): Promise<T> {
    return this.request<T>('GET', path);
  }

  post<T>(path: string, body: unknown = {}): Promise<T> {
    return this.request<T>('POST', path, body);
  }

  put<T>(path: string, body: unknown): Promise<T> {
    return this.request<T>('PUT', path, body);
  }

  delete<T>(path: string): Promise<T> {
    return this.request<T>('DELETE', path);
  }

  list<T>(path: string): Promise<T[]> {
    return this.get<T[]>(path);
  }

  create<T>(path: string, body: unknown): Promise<T> {
    return this.post<T>(path, body);
  }

  update<T>(path: string, id: string, body: unknown): Promise<T> {
    return this.put<T>(`${path}/${id}`, body);
  }

  remove(path: string, id: string): Promise<unknown> {
    return this.delete(`${path}/${id}`);
  }

  // ---- service ---------------------------------------------------------------------------------------------------

  health(): Promise<{ status: string; version: string | null; dataFolder: string; appConfig: string }> {
    return this.get('/api/health');
  }

  settings(): Promise<AppConfig> {
    return this.get('/api/settings');
  }

  saveSettings(config: AppConfig): Promise<{ ok: boolean; restartRequired: boolean }> {
    return this.put('/api/settings', config);
  }

  /** The automatic merge master switch (WI-145 R2); the general settings save never changes it. */
  setAutoMerge(enabled: boolean): Promise<unknown> {
    return this.put('/api/settings/auto-merge', { enabled });
  }

  /** One Project's automatic merge switch (WI-145 R1); the general project save never changes it. */
  setProjectAutoMerge(id: string, enabled: boolean): Promise<unknown> {
    return this.put(`/api/projects/${id}/auto-merge`, { enabled });
  }

  /** A Project's "Sync without a remote" switch (WI-151 R15); only this call changes it. */
  setProjectSyncWithoutRemote(id: string, enabled: boolean): Promise<unknown> {
    return this.put(`/api/projects/${id}/sync-without-remote`, { enabled });
  }

  /** DevCraft Announce status (WI-140 R9.2). */
  announceStatus(): Promise<AnnounceStatus> {
    return this.get('/api/announce/status');
  }

  /** Queues the Test Announcement; 409 when speech is unavailable (WI-140 R8.4). */
  testAnnouncement(): Promise<AnnounceStatus> {
    return this.post('/api/announce/test');
  }

  tick(): Promise<unknown> {
    return this.post('/api/loop/tick');
  }

  // ---- trello ----------------------------------------------------------------------------------------------------

  trelloConnection(): Promise<TrelloConnectionStatus> {
    return this.get('/api/trello/connection');
  }

  /** Starts the Trello sign-in. A null key reuses the saved one. */
  connectTrello(body: { apiKey: string | null }): Promise<{ authorizeUrl: string }> {
    return this.post('/api/trello/connect', body);
  }

  trelloBoards(): Promise<TrelloBoard[]> {
    return this.get('/api/trello/boards');
  }

  trelloLists(boardId: string): Promise<TrelloList[]> {
    return this.get(`/api/trello/boards/${encodeURIComponent(boardId)}/lists`);
  }

  trelloWatchers(): Promise<TrelloWatcherView[]> {
    return this.get('/api/watchers/trello');
  }

  createTrelloWatcher(body: TrelloWatcherRequest): Promise<TrelloWatcherView> {
    return this.post('/api/watchers/trello', body);
  }

  deleteTrelloWatcher(id: string): Promise<unknown> {
    return this.delete(`/api/watchers/trello/${encodeURIComponent(id)}`);
  }

  pollTrelloWatchers(): Promise<TrelloWatcherView[]> {
    return this.post('/api/watchers/trello/poll');
  }

  // ---- devcraft manager (WI-128) ---------------------------------------------------------------------------------

  managerSettings(): Promise<ManagerSettings> {
    return this.get('/api/manager/settings');
  }

  /** Saves the fields that are set; a new effective origin resets the connection (R3). */
  saveManagerSettings(body: ManagerSettingsRequest): Promise<ManagerSettingsSaveResponse> {
    return this.put('/api/manager/settings', body);
  }

  managerStatus(): Promise<ManagerStatus> {
    return this.get('/api/manager/status');
  }

  /** Starts a sign-in; the caller opens authorizeUrl in the browser and the service's loopback listener does the rest. */
  connectManager(): Promise<{ authorizeUrl: string }> {
    return this.post('/api/manager/connect');
  }

  /** Always removes the local sign-in; the warning says when Manager could not be told (R14). */
  disconnectManager(): Promise<ManagerDisconnectResponse> {
    return this.delete('/api/manager/connection');
  }

  /** Queues a sync cycle now (202); it does not wait for the cycle. */
  syncManager(): Promise<{ ok: boolean }> {
    return this.post('/api/manager/sync');
  }

  /** Requests a reconciliation; 409 until Manager publishes the safe-full-sync capability. */
  reconcileManager(): Promise<{ ok: boolean }> {
    return this.post('/api/manager/reconcile');
  }

  /** One page of the held list (WI-151 TASK-104); stored values only. */
  managerHeld(query: ManagerHeldQuery = {}): Promise<ManagerHeldPage> {
    const params = Object.entries(query)
      .filter(([, value]) => value !== undefined && value !== null && String(value).trim() !== '')
      .map(([key, value]) => `${key}=${encodeURIComponent(String(value).trim())}`);
    return this.get('/api/manager/held' + (params.length ? '?' + params.join('&') : ''));
  }

  managerCompleteness(): Promise<ManagerCompleteness> {
    return this.get('/api/manager/completeness');
  }

  retryManagerHeld(body: ManagerHeldRetryRequest): Promise<ManagerActionCount> {
    return this.post('/api/manager/held/retry', body);
  }

  resendManager(body: ManagerResendRequest): Promise<ManagerActionCount> {
    return this.post('/api/manager/resend', body);
  }

  /** Reads DevCraft Manager's inventory: only when the operator asks for it. */
  managerResendCandidates(): Promise<ManagerResendCandidates> {
    return this.get('/api/manager/resend-candidates');
  }

  // ---- board & features ------------------------------------------------------------------------------------------

  board(includeClosed: boolean): Promise<BoardResponse> {
    return this.get(includeClosed ? '/api/board?includeClosed=true' : '/api/board');
  }

  features(filter: { workItemId?: string; projectId?: string } = {}): Promise<FeatureCard[]> {
    const query = new URLSearchParams();
    if (filter.workItemId) query.set('workItemId', filter.workItemId);
    if (filter.projectId) query.set('projectId', filter.projectId);
    const qs = query.toString();
    return this.get(`/api/features${qs ? `?${qs}` : ''}`);
  }

  feature(id: string): Promise<FeatureDetail> {
    return this.get(`/api/features/${id}`);
  }

  saveDoc(featureId: string, type: FileType, contents: string): Promise<DocSaved> {
    return this.put(`/api/features/${featureId}/docs/${type}`, { contents });
  }

  /** Records that a log entry has been handled; the note says how (WI-132 R3.8). */
  resolveLog(featureId: string, logId: string, note: string): Promise<unknown> {
    return this.post(`/api/features/${featureId}/logs/${logId}/resolve`, { note });
  }

  /** Makes a resolved log entry required again (WI-132 R3.8). */
  reopenLog(featureId: string, logId: string): Promise<unknown> {
    return this.post(`/api/features/${featureId}/logs/${logId}/reopen`, {});
  }

  addLog(featureId: string, comment: string): Promise<unknown> {
    return this.post(`/api/features/${featureId}/log`, { comment });
  }

  runFeature(id: string): Promise<unknown> {
    return this.post(`/api/features/${id}/run`);
  }

  unblockFeature(id: string, comment: string | null): Promise<unknown> {
    return this.post(`/api/features/${id}/unblock`, { comment });
  }

  returnFeature(id: string, comment: string): Promise<unknown> {
    return this.post(`/api/features/${id}/return`, { comment });
  }

  /** Merge Locally (WI-143 R10): unconfirmed answers 409 with the preview; confirmed merges the previewed commit. */
  mergeLocally(id: string, body: MergeLocallyRequest): Promise<MergeLocallyResponse> {
    return this.post<MergeLocallyResponse>(`/api/features/${id}/merge-locally`, body);
  }

  /** Re-reads the repository and records a merge made by hand (WI-143 R10.7). */
  recheckLocalMerge(id: string): Promise<MergeLocallyResponse> {
    return this.post<MergeLocallyResponse>(`/api/features/${id}/merge-locally/recheck`, {});
  }

  completeFeature(id: string, confirmed: boolean): Promise<unknown> {
    return this.post(`/api/features/${id}/complete`, { confirmed });
  }

  /** Moves an Implementation Feature to Approval or Complete by hand; unconfirmed it answers 409 with a warning. */
  moveFeature(id: string, target: FeatureMoveTarget, confirmed: boolean): Promise<unknown> {
    return this.post(`/api/features/${id}/move`, { target, confirmed });
  }

  cancelFeature(id: string): Promise<unknown> {
    return this.post(`/api/features/${id}/cancel`);
  }

  releaseCopy(id: string): Promise<unknown> {
    return this.post(`/api/features/${id}/release-copy`);
  }

  makeSafeRelease(id: string): Promise<unknown> {
    return this.post(`/api/features/${id}/make-safe-release`);
  }

  exportFeature(id: string): Promise<string> {
    return this.request<string>('GET', `/api/features/${id}/export`, undefined, 'text');
  }

  uploadImage(featureId: string, file: File): Promise<ImageUploadResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.post(`/api/features/${featureId}/images`, form);
  }

  // ---- work items ------------------------------------------------------------------------------------------------

  workItems(): Promise<WorkItemSummary[]> {
    return this.get('/api/workitems');
  }

  workItem(id: string): Promise<WorkItemDetail> {
    return this.get(`/api/workitems/${id}`);
  }

  createWorkItem(body: WorkItemRequest): Promise<WorkItemSummary> {
    return this.post('/api/workitems', body);
  }

  updateWorkItem(id: string, body: WorkItemRequest): Promise<WorkItemSummary> {
    return this.put(`/api/workitems/${id}`, body);
  }

  addWorkItemProject(id: string, projectId: string, writes: boolean, confirm = false): Promise<unknown> {
    return this.post(`/api/workitems/${id}/projects`, { projectId, writes, confirm });
  }

  setWorkItemProjectWrites(id: string, projectId: string, writes: boolean, confirm = false): Promise<unknown> {
    return this.put(`/api/workitems/${id}/projects/${projectId}`, { writes, confirm });
  }

  removeWorkItemProject(id: string, projectId: string, confirm = false): Promise<unknown> {
    return this.delete(`/api/workitems/${id}/projects/${projectId}${confirm ? '?confirm=true' : ''}`);
  }

  /** Opens WorkItem Init in the operator's default terminal. */
  initInteractive(id: string): Promise<unknown> {
    return this.post(`/api/workitems/${id}/init-interactive`);
  }

  /** Dismisses the Work Item's last error, named by its lastErrorAt exactly as received (WI-4 R2.2). */
  dismissWorkItemError(id: string, errorAt: string | null): Promise<unknown> {
    return this.post(`/api/workitems/${id}/dismiss-error`, { errorAt });
  }

  rerunInit(id: string): Promise<unknown> {
    return this.post(`/api/workitems/${id}/rerun-init`);
  }

  markReady(id: string): Promise<unknown> {
    return this.post(`/api/workitems/${id}/ready`);
  }

  cancelWorkItem(id: string): Promise<unknown> {
    return this.post(`/api/workitems/${id}/cancel`);
  }

  importWorkItem(id: string, reference: string): Promise<unknown> {
    return this.post(`/api/workitems/${id}/import`, { reference });
  }

  /** Creates a Work Item from a tracker URL and starts the import agent. */
  importWorkItemFromUrl(body: ImportUrlRequest): Promise<ImportUrlResult> {
    return this.post('/api/workitems/import-url', body);
  }

  // ---- catalog ---------------------------------------------------------------------------------------------------

  projectLinks(id: string): Promise<ProjectLinks> {
    return this.get(`/api/projects/${id}/links`);
  }

  saveProjectLinks(id: string, links: ProjectLinks): Promise<unknown> {
    return this.put(`/api/projects/${id}/links`, links);
  }

  /** Copies skills, standards, architectures and templates from a DevCraft 1.x profile into the library. */
  importLibraryV1(): Promise<LibraryImportResult> {
    return this.request<LibraryImportResult>('POST', '/api/library/import-v1');
  }

  /** Imports skills, standards, architectures, templates and governance from a GitHub library repository (R3). */
  importLibraryRepo(url: string): Promise<LibraryRepoImportReport> {
    return this.post('/api/library/import-repo', { url });
  }

  importProjectsV1(): Promise<ProjectImportResult> {
    return this.request<ProjectImportResult>('POST', '/api/projects/import-v1');
  }

  importSituationV1(): Promise<SituationImportResult> {
    return this.request<SituationImportResult>('POST', '/api/situation/import-v1');
  }

  libraryPath(kind: LibraryKind): string {
    return `/api/library/${kind}`;
  }

  agentSystems(): Promise<AgentSystem[]> {
    return this.get('/api/agent-systems');
  }

  saveAgentSystem(system: AgentSystem): Promise<unknown> {
    return this.put(`/api/agent-systems/${system.id}`, system);
  }

  scanAgentSystems(): Promise<AgentScanResult> {
    return this.post('/api/agent-systems/scan');
  }

  /** Starts a Summary run for one level of the configured scale (R5). */
  summarize(level: SummaryType): Promise<SummarizeResult> {
    return this.post('/api/situation/summarize', { level });
  }

  /** Situation log entries or summaries, filtered by text, date range or parent summary (R5.9). */
  situationList<T>(kind: 'sa-log' | 'summaries', filter: { contains?: string; from?: string; to?: string; summaryId?: string } = {}): Promise<T[]> {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(filter)) {
      if (value) params.set(key, value);
    }
    const text = params.toString();
    return this.get(`/api/${kind}${text ? `?${text}` : ''}`);
  }

  /** Scans a Repo Group folder again: adds new working copies and marks missing ones (R7). */
  rescanRepoGroup(id: string): Promise<RepoScanReport> {
    return this.post(`/api/repo-groups/${id}/rescan`);
  }

  /** Locks a Repo Group: no new assignment until unlocked; existing holders keep their copies (WI-143 R4). */
  lockRepoGroup(id: string, note: string | null): Promise<RepoGroup> {
    return this.post(`/api/repo-groups/${id}/lock`, { note });
  }

  unlockRepoGroup(id: string): Promise<RepoGroup> {
    return this.post(`/api/repo-groups/${id}/unlock`);
  }

  /** Opens VS Code or a terminal at a stored copy on the service's machine (WI-143 R2). */
  launch(request: LaunchRequest): Promise<{ launched: boolean; message: string }> {
    return this.post('/api/launch', request);
  }

  /** The copies a Feature can open and whether each app can (WI-143 A3). */
  launchTargets(featureId: string): Promise<LaunchTargets> {
    return this.get(`/api/features/${featureId}/launch-targets`);
  }

  /** The group's copies with live Git state and holders (WI-6 Req 21). Read-only. */
  repoGroupDetails(id: string): Promise<RepoGroupDetails> {
    return this.get(`/api/repo-groups/${id}/details`);
  }

  /** What Reset Repository would do to one copy; changes nothing. */
  repoResetPreview(id: string): Promise<RepoResetPreview> {
    return this.get(`/api/repos/${id}/reset-preview`);
  }

  /** Reset Repository. Unconfirmed, the service answers 409 with a warning describing the effects. */
  resetRepo(id: string, confirmed: boolean, expectedFeatureIds?: string[]): Promise<{ ok: boolean }> {
    // The holders the operator saw; the service asks again (409 warning) when they changed since the preview.
    return this.post(`/api/repos/${id}/reset`, expectedFeatureIds ? { confirmed, expectedFeatureIds } : { confirmed });
  }

  /** Runs the verified reset again for a copy whose cleanup failed. */
  retryRepoCleanup(id: string): Promise<{ ok: boolean }> {
    return this.post(`/api/repos/${id}/cleanup/retry`);
  }

  /** The Desktop Agent Instructions text, from the shared preamble (R2). */
  agentInstructions(): Promise<AgentInstructions> {
    return this.get('/api/agent-instructions');
  }

  /** Opens an AI Assistance session in the operator's terminal (R11). */
  assistLaunch(request: AssistLaunchRequest): Promise<{ launched: boolean; launchId?: string; workingDirectory?: string }> {
    return this.post('/api/assist/launch', request);
  }

  /** The terminals the service can open on this platform, and the current choice (R12). */
  terminals(): Promise<TerminalsResponse> {
    return this.get('/api/terminals');
  }

  /** VS Code installs, discovered on every call (WI-143 R1.7). */
  editors(): Promise<EditorsResponse> {
    return this.get('/api/editors');
  }

  serviceLogDates(): Promise<string[]> {
    return this.get('/api/service-log/dates');
  }

  serviceLog(query: ServiceLogQuery): Promise<ServiceLogPage> {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== '') params.set(key, String(value));
    }
    const text = params.toString();
    return this.get(`/api/service-log${text ? `?${text}` : ''}`);
  }

  addModel(systemId: string, name: string, value: string): Promise<{ id: string }> {
    return this.post(`/api/agent-systems/${systemId}/models`, { name: name || null, value });
  }

  addLevel(systemId: string, name: string, value: string): Promise<{ id: string }> {
    return this.post(`/api/agent-systems/${systemId}/levels`, { name: name || null, value });
  }

  agents(kind: 'agents' | 'review-agents'): Promise<AgentListEntry[]> {
    return this.get(`/api/${kind}`);
  }

  saveAgent(kind: 'agents' | 'review-agents', id: string | null, body: AgentRequest): Promise<{ id: string }> {
    return id ? this.put(`/api/${kind}/${id}`, body) : this.post(`/api/${kind}`, body);
  }

  deleteAgent(kind: 'agents' | 'review-agents', id: string): Promise<unknown> {
    return this.delete(`/api/${kind}/${id}`);
  }
}

function toApiError(e: unknown): unknown {
  if (e instanceof HttpErrorResponse) {
    let body: unknown = e.error;
    if (typeof body === 'string') {
      try {
        body = JSON.parse(body);
      } catch {
        // plain text body
      }
    }
    const record = body && typeof body === 'object' ? (body as Record<string, unknown>) : {};
    const error = typeof record['error'] === 'string' ? (record['error'] as string) : null;
    const warning = typeof record['warning'] === 'string' ? (record['warning'] as string) : null;
    if (e.status === 0) {
      return new ApiError(0, 'Cannot reach the Local DevCraft API. Is the service running?', null);
    }
    if (e.status === 401) {
      return new ApiError(401, error ?? 'The API token was rejected. Check the token in Settings.', null);
    }
    return new ApiError(e.status, error ?? (warning ? null : e.message), warning, record);
  }
  return e;
}
