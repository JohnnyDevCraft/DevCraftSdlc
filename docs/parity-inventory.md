# CLI and UI Parity Inventory

Every UI route, control and API call, its CLI equivalent and the test that covers it (R9.1), and the disposition of
every existing CLI command and menu action (R9.2). Seeded from Research Topic 2 and completed in Package 9.

`ParityInventoryTests.EveryUiApiCallHasCliEquivalentAndTest` parses the UI's `core/api.service.ts` and this file: every
endpoint the UI client calls must have a row with status Parity, CLI differs, Visual only or Unused by the UI, and every
test named here must exist in the Cli, Core or Service test assemblies. `DispositionTests.EveryLegacyCommandRecorded`
checks the disposition table at the end.

Status values:

- **Parity**: the CLI does what the UI does.
- **CLI adds**: the CLI does more than the UI (the card asked for it and the API already supports it).
- **CLI differs**: same data and rules, different interaction.
- **Visual only**: a presentation difference with no CLI equivalent needed.
- **Unused by the UI**: the UI's API client has the method, but no screen calls it. The row names the test that covers
  the endpoint.

"CLI differs" counts as parity: the same data and rules reach the service, through a different interaction.

## Foundation

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Browser token field | bearer token on every `/api` call | `DevCraftApiConnection` reads `<DataFolder>/api-token` on every call and redacts it | `DevCraftApiConnectionTests`, `CliServiceIntegrationTests.AuthenticatesWithTokenFile` | Visual only |
| Health indicator (every 10 s) | `GET /api/health` | Probed at startup; data folder checked against the token's folder; unreachable at any time opens the recovery menu | `ServiceUnavailableMenuTests`, `CliServiceIntegrationTests.DataFolderMismatchShowsRecovery` | CLI differs |
| Live refresh | `GET /api/events` (Server-Sent Events) | The CLI does not subscribe; it refreshes on demand (`r`, F5), on screen entry and after each action (AN-24) | `NavigableListTests` | CLI differs |
| App navigation (routes) | - | Main menu: Board, Work Items, Projects, Repository Groups, Agents, Library, Situational Awareness, DevCraft Settings, Exit | `MainMenuTests.OrderMatchesSpec` | Parity |
| - | `GET /api/repo-groups`, `GET /api/repos`, `GET /api/projects` | Launch scope from the repository root; header shows `Scope: <Project>` or `Scope: Global` | `ScopeResolverTests`, `LaunchScopeServiceTests`, `CliLogoScopeTests` | CLI adds |
| AI Assist buttons (Feature, Work Item, Project, Repo, Situation, Person, Log entry, Summary) | `POST /api/assist/launch` | `AssistAction` from each screen: question, then agent system name, model and level values | `AssistActionTests.AssistSendsNamesAndValues` | Parity |
| `tick()` client method (no screen calls it) | `POST /api/loop/tick` | None needed: the service runs the loop on its own timer | `RepoResetGateApiTests.Reset_WhileRunning_TickWaitsAndCannotAllocate` | Unused by the UI |
| Markdown preview of documents, comments and summaries | - | Text is printed as stored; documents are edited in `EditText` | `FeatureDetailScreenTests.ShowsAllSections` | Visual only |
| Badge and status colors | - | The badge and status words are printed; colors come from the console theme | `BoardScreenTests.ShowsBadges` | Visual only |
| Toasts and inline notices after an action | - | The service's message is printed as a status line, and the screen refreshes | `BoardScreenTests.ActionRefreshesTheBoard` | Visual only |
| Native folder chooser (desktop app only) | - | Folders are typed into a pre-filled `EditFields` form | `LibraryImportCliTests.FolderPromptDefaultsToProfile` | Visual only |

## Board

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Kanban columns | `GET /api/board` | Board is one list in column order, not columns | `BoardScreenTests.ShowsBadges` | Visual only |
| Feature card (name, status, project, work item) | `GET /api/board` | One `NavigateList` row per card: name, status, project, work item | `BoardScreenTests.ShowsBadges`, `FeatureCommandTests.ListReadsApi` | Parity |
| Card badges (Running, Run requested, Waiting for operator, Waiting for a working copy, No agent, Waiting for a slot) | `GET /api/board` | The same six badges and words on the row | `BoardScreenTests.ShowsBadges` | Parity |
| Show closed toggle | `GET /api/board?includeClosed=true` | `t` shows or hides Complete and Canceled | `BoardScreenTests.ClosedToggleRefetchesWithIncludeClosed` | Parity |
| - (the UI has no Board filters) | (client-side over `GET /api/board`) | `/` filters by project or work item, inside the launch scope | `BoardScreenTests.ProjectFilterStaysInsideScope`, `BoardScreenTests.WorkItemFilter` | CLI adds |
| `features()` client method with `workItemId` and `projectId` (no screen calls it) | `GET /api/features` | The Board filters client-side instead (row above) | `FeatureListApiTests.FiltersByWorkItemAndProject` | Unused by the UI |
| Loop errors banner | `GET /api/board` (`report.errors`) | "Loop errors" section above the cards | `BoardScreenTests.ShowsLoopErrors` | Parity |
| Live board refresh | `GET /api/events` | `r`, on entry and after every action (AN-24) | `FeatureActionsIntegrationTests.CardRefreshesAfterAction`, `BoardScreenTests.ActionRefreshesTheBoard` | CLI differs |
| Card click opens details | `GET /api/features/{id}` | Space or Enter opens the card menu; its first entry is Open details (AN-04) | `BoardScreenTests.SpaceOpensActions`, `BoardScreenTests.CardMenuFirstEntryOpensDetails` | CLI differs |
| Run | `POST /api/features/{id}/run` | Card menu > Run (only when eligible) | `FeatureActionEligibilityTests.RunOnlyWhenWaitingForOperatorIdleAndOpen`, `BoardScreenTests.ActionRefreshesTheBoard` | Parity |
| Unblock (optional comment) | `POST /api/features/{id}/unblock` | Card menu > Unblock, optional comment in `EditText` | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease` | Parity |
| Complete (confirm when warned) | `POST /api/features/{id}/complete` | Card menu > Complete; sent unconfirmed, the service warning is asked | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease` | Parity |
| Return to Implementation (comment required) | `POST /api/features/{id}/return` | Card menu > Return to Implementation; empty comment sends nothing | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease` | Parity |
| Move to Approval / Move to Complete | `POST /api/features/{id}/move` | Card menu > Move to Approval / Move to Complete, with the service confirm | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease` | Parity |
| Cancel (confirm) | `POST /api/features/{id}/cancel` | Card menu > Cancel, confirmed | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease`, `FeatureActionEligibilityTests.CancelWhenOpenEvenWhileActive` | Parity |
| Release working copy (confirm) | `POST /api/features/{id}/release-copy` | Card menu > Release working copy, confirmed | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease`, `FeatureActionEligibilityTests.ReleaseWhenCopyAndIdleIncludingClosed` | Parity |
| Make safe and release (after a 409 on a Feature with a branch) | `POST /api/features/{id}/make-safe-release` | Offered with the command list after Release is refused | `FeatureActionsIntegrationTests.ReleaseRefusedOffersMakeSafe`, `FeatureActionEligibilityTests.MakeSafeOnlyAfterRelease409ErrorWithBranch` | Parity |
| - | `git` in the working copy | Card menu > Commit Code, Switch and Pull, Create Branch, Merge From (hidden while an agent runs) | `GitFeatureActionsTests.UsesWorkingCopyNotCwd`, `GitFeatureActionsTests.ReadsBranchTemplateFromApiSettings`, `GitFeatureActionsTests.HiddenWhileAgentRunning` | CLI adds |
| - | `GET /api/features/{id}/context` | Card menu > Start a conversation about the feature (interactive agent in the working copy) | `FeatureConversationTests.LaunchesInWorkingCopyWithContextPrompt` | CLI adds |
| Open in VS Code / Open in Terminal (rc.1): Feature details Repo group row buttons, Work Item row menu; one copy opens at once, several ask with the own copy first | `GET /api/features/{id}/launch-targets`, `POST /api/launch` (`{target, featureId, repoId?}`; 409 with the reason) | Card menu > Open in VS Code / Open in Terminal (replaces Open working copy); the service opens the app, the CLI starts no process and returns to the menu; several copies ask, own first | `CardMenuTests.OpenInVsCodeCallsLaunchEndpointAndReturnsToMenu`, `CardMenuTests.OpenInTerminalFailureShowsMessageAndStays`, `CardMenuTests.MultiRepoAsksForCopyOwnFirst`, `CliLaunchNonBlockingTests.LaunchReturnsImmediatelyAndStartsNoLocalProcess`, `LaunchApiTests.MultiRepoListsHeldCopiesOwnFirst` | Parity |
| One action list for card, details and row menu (rc.1) | - | `FeatureActionEligibility.Available`, checked against `tests/fixtures/feature-action-eligibility.json` like the UI | `FeatureActionEligibilityParityTests.CliMatchesSharedFixture` | Parity |
| - | `GET /api/board` | `devcraft feature list` prints the cards | `FeatureCommandTests.ListReadsApi`, `FeatureCommandIntegrationTests.NoFeatureIndexWrite` | CLI adds |

## Feature detail

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Feature detail page (status, project, work item, branch, working copy, pull request, description) | `GET /api/features/{id}` | `FeatureDetailScreen` header | `FeatureDetailScreenTests.ShowsAllSections` | Parity |
| Runs, history, comments | `GET /api/features/{id}` (`runs`, `logs`) | Runs, History and Comments sections | `FeatureDetailScreenTests.ShowsAllSections` | Parity |
| Documents tabs | `GET /api/features/{id}` (`docs`) | Documents list; View shows a document | `FeatureDetailScreenTests.ShowsAllSections`, `FeatureDetailScreenTests.ViewShowsAttachmentReadOnly` | Parity |
| Document editor (PRDossier, Communication, Spec, Research, Tasks, Analysis, Issues, Results) | `PUT /api/features/{id}/docs/{type}` | Edit document opens `EditText`; save sends `PUT`, cancel discards | `FeatureDetailScreenTests.EditSavesEditableDocType`, `FeatureDetailScreenTests.CancelDiscards` | Parity |
| Work Item Dossier and attachments read-only | - | Not offered for editing | `FeatureDetailScreenTests.DossierAndAttachmentsReadOnly` | Parity |
| Add comment | `POST /api/features/{id}/log` | Add comment (`EditText` draft) | `FeatureExtrasTests.CommentPosted` | Parity |
| Resolve a log entry (required note) | `POST /api/features/{id}/logs/{logId}/resolve` | Resolve a log entry (`EditText` note) | `FeatureDetailViewResolutionTests.ResolveUsesTerminalGuiFormAndSendsNote` | Parity |
| Reopen a log entry | `POST /api/features/{id}/logs/{logId}/reopen` | Reopen a log entry | `FeatureDetailViewResolutionTests.ReopenOffersResolvedEntries` | Parity |
| Image upload into the comment | `POST /api/features/{id}/images` | Add image from a file path; Markdown appended to the draft | `FeatureExtrasTests.ImageUploadAppendsMarkdown`, `FeatureExtrasTests.ImageUploadRejectsMissingFile` | Parity |
| Export | `GET /api/features/{id}/export` | Export writes to a file path (default `./<feature-slug>.md`) | `FeatureExtrasTests.ExportWritesFile` | Parity |
| AI Assist | `POST /api/assist/launch` (target Feature) | AI Assist: question, agent system, model and level | `FeatureExtrasTests.AssistSendsNamesAndValues` | Parity |
| Card actions on the detail page | (as Board) | The card menu without Open details | `FeatureActionsIntegrationTests.UnblockCompleteReturnMoveCancelRelease` | Parity |

## Work Items

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Work Items nav entry | - | Main menu > Work Items: List Work Items, Create Work Item, Import from URL, Back | `WorkItemsMenuTests.EntriesMatchPlan`, `WorkItemsMenuTests.MainMenuOpensWorkItemsAndListCallsService` | Parity |
| `/work-items` list (number, name, system, status, running badge, automation, features, created) | `GET /api/workitems` | `WorkItemListScreen` rows with the same columns; Space or Enter opens | `WorkItemListScreenTests.ShowsColumns`, `WorkItemListScreenTests.SpaceOpensDetail` | Parity |
| List search and filters (status, system, automation) | - | `/` opens search (name or number) and the status, system and automation filters | `WorkItemListScreenTests.SearchAndFilter` | Parity |
| - | `GET /api/workitems?projectId=` (new, includes multi-project items; rows carry `projects`) | In project scope the list asks the service for that Project's items | `WorkItemListApiTests.FilterByProjectIncludesMultiProjectItems`, `WorkItemListApiTests.ListIncludesProjectIds`, `WorkItemListScreenTests.ScopedUsesProjectIdFilter` | CLI adds |
| `/work-items/new` form | `POST /api/workitems` (real `featureCount` in the response) | `WorkItemEditor.Create`: pre-filled Terminal.Gui fields, system and automation choices, text editor for description, repro steps and acceptance criteria; project scope preselects the Project | `WorkItemFormTests.AllFieldsRoundTrip`, `WorkItemFormTests.ScopedCreatePreselectsProject`, `WorkItemListApiTests.PostAndPutReturnRealFeatureCount` | Parity |
| `/work-items/:id/edit` form | `PUT /api/workitems/{id}` | `WorkItemEditor.Edit`; never sends `projects`, so no link is replaced (AN-02) | `WorkItemFormTests.EditOmitsProjectsSoNoLinkIsReplaced` | CLI differs |
| Project links editor (add, Writes or Reference Only, remove; locked while closed or Init runs) | `POST /api/workitems/{id}/projects`, `PUT /api/workitems/{id}/projects/{projectId}`, `DELETE /api/workitems/{id}/projects/{projectId}` with confirm | Detail > Manage Project links (`WorkItemLinksScreen`), one link per call, service warning confirmed by the operator | `WorkItemLinkIntegrationTests.AddRemoveToggleWrites`, `.EditNeverDropsOtherLink`, `.InitializedWorkWarnsAndConfirms`, `.LockedWhileClosed` | Parity |
| `/work-items/:id` detail (status, repo group, waiting state, last error, Projects, Features with branch and PR, active runs, text) | `GET /api/workitems/{id}` | `WorkItemDetailScreen` prints every section, then the actions | `WorkItemDetailAndActionsTests.ShowsAllSections` | Parity |
| Feature link in the detail table | - | Detail > Open a linked Feature, through `CliScreens.OpenFeature` (Package 2's Feature detail) | `WorkItemDetailAndActionsTests.LinkedFeatureOpensThroughScreens` | Parity |
| Mark Ready (disabled without a Project) | `POST /api/workitems/{id}/ready` | Detail > Mark Ready; refuses with the UI's message when no Project is linked | `WorkItemDetailAndActionsTests.MarkReadyRequiresProject`, `.ActionVisibilityMatchesUi` | Parity |
| Cancel (with confirmation) | `POST /api/workitems/{id}/cancel` | Detail > Cancel Work Item, same confirmation text | `WorkItemDetailAndActionsTests.CancelAndReleaseUseTheUiConfirmations` | Parity |
| Import from tracker (ADO, Jira, Trello) | `POST /api/workitems/{id}/import` | Detail > Import from tracker; reference pre-filled in a Terminal.Gui field | `WorkItemDetailAndActionsTests.ImportFromTrackerPrefillsReference` | Parity |
| Rerun Init (waiting for Repo Group) | `POST /api/workitems/{id}/rerun-init` | Detail > Rerun Init | `WorkItemDetailAndActionsTests.ActionVisibilityMatchesUi` | Parity |
| Run Init interactively (after an init failure) | `POST /api/workitems/{id}/init-interactive` | Detail > Run Init interactively | `WorkItemDetailAndActionsTests.ActionVisibilityMatchesUi` | Parity |
| Dismiss last error | `POST /api/workitems/{id}/dismiss-error` | Detail > Dismiss last error, sending `lastErrorAt` exactly as the service wrote it | `WorkItemDetailAndActionsTests.DismissErrorSendsExactErrorAt` | Parity |
| Feature row menu (rc.1: replaces Release copy; same actions as the card), Release copy, Make safe and release | `POST /api/features/{id}/release-copy`, `POST /api/features/{id}/make-safe-release` | Detail > Feature actions… > pick a Feature > the card menu's action list; Release keeps the same confirmations | `WorkItemDetailAndActionsTests.CancelAndReleaseUseTheUiConfirmations`, `WorkItemDetailScreenTests.FeatureActionsOffersSameListAsCardMenu`, `WorkItemDetailContractTests.FeatureRowCarriesRunFields` | Parity |
| AI Assist (Work Item) | `POST /api/assist/launch` | Detail > AI Assist | `WorkItemDetailAndActionsTests.ActionVisibilityMatchesUi`, `AssistActionTests.AssistSendsNamesAndValues` | Parity |
| Refresh button, live updates | `GET /api/workitems/{id}` | Detail reloads after every action and on Refresh | `WorkItemDetailAndActionsTests.DismissErrorSendsExactErrorAt` | CLI differs |
| Import from URL dialog | `GET /api/agent-systems`, `GET /api/settings`, `POST /api/workitems/import-url` | Work Items > Import from URL: system, URL, agent system, model, level (built-in agent first), sent as ids; opens the new item | `ImportFromUrlTests.SendsIdsAndPreselectsBuiltIn`, `.OpensReturnedWorkItem`, `.RejectsNonHttpUrlWithoutSending` | Parity |
| Lifecycle (Init, Features) | - | Only the service creates Features; CLI and UI orders give the same state | `WorkItemRoundTripIntegrationTests.CliCreateUiEditReadyGivesSameState`, `.CliNeverCreatesAFeature` | Parity |

## Projects

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Projects list | `GET /api/projects` | Projects > Projects (navigable list); in project scope it opens straight into that project | `ProjectsScreenTests.ScopedShowsOnlyProject` | Parity |
| New Project, edit, Delete (name, remote URL, description) | `POST /api/projects`, `PUT /api/projects/{id}`, `DELETE /api/projects/{id}` | `n` on the list, Edit and Delete on a project; edits are pre-filled forms saved read-change-write | `ProjectsScreenTests.CrudFields` | Parity |
| Document tabs (architecture, discovery, theme, design, standards, model, governance) | `GET /api/projects/{id}`, `PUT /api/projects/{id}` | Documents: View or Edit (text editor) each of the seven; a save changes only that field on a fresh GET | `ProjectsScreenTests.SevenDocumentsEditable`, `ProjectsScreenTests.SaveChangesOnlyEditedField`, `ProjectRoundTripIntegrationTests.CliEditVisibleViaApiAndBack` | Parity |
| Links (standards, architectures, governance) | `GET /api/projects/{id}/links`, `PUT /api/projects/{id}/links`, `GET /api/library/{kind}` | Links and Repositories: Add or Remove over library items; every save sends the whole three-list replace | `ProjectsScreenTests.LinksWholeListReplace` | CLI differs |
| Repositories of a project | `GET /api/repos`, `POST /api/repos`, `PUT /api/repos/{id}`, `DELETE /api/repos/{id}` | Links and Repositories > Repositories: add, move a repository here, remove (record only) | `ReposScreenTests.AddEditRemove` | CLI adds |
| Import projects from DevCraft 1.x | `POST /api/projects/import-v1` | Projects > Import Version 1 Projects: nine counters, notes and errors | `ProjectsScreenTests.ImportV1ShowsNineCounters` | Parity |
| AI Assist (Project) | `POST /api/assist/launch` | AI Assist on a project | `AssistActionTests.AssistSendsNamesAndValues` | Parity |
| - | `GET /api/projects/{id}`, `PUT /api/projects/{id}` | Project Discovery, Design, Theme, Setup: interactive agent in the checkout with the temp hand-back folder; only confirmed changed fields are saved (AN-10) | `AdaptedProjectFlowsTests.InteractiveFlowUsesProjectContext`, `.InteractiveHandbackWritesOnlyConfirmedChangedFields`, `.HandbackFolderDeletedAfterRun` | CLI adds |
| - | `GET /api/projects/{id}`, `PUT /api/projects/{id}` | Import SpecKit Constitution, Infer Project Details: built-in agent headless, Research Topic 10 mapping, only changed fields written | `AdaptedProjectFlowsTests.ConstitutionImportMapsFields`, `.AgentWorkflowStateReportedNotStored`, `.InferDetailsWritesOnlyChangedFields`, `.InvalidJsonWritesNothing` | CLI adds |
| - | `GET /api/library/templates`, `POST /api/projects` | Projects > Create Project: pick a project type, create the record, then the interactive conversation in the target folder | `AdaptedProjectFlowsTests.CreateProjectListsTemplatesAndCreatesRecord` | CLI adds |

## Repository Groups

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Repo Groups list | `GET /api/repo-groups` | Repository Groups > Repo Groups (navigable list) | `RepoGroupsScreenTests.CrudSendsAllFields` | Parity |
| New, edit, Delete group (name, path, sort order, For PRs) | `POST /api/repo-groups`, `PUT /api/repo-groups/{id}`, `DELETE /api/repo-groups/{id}` | `n`, Edit and Delete; pre-filled form with all four fields | `RepoGroupsScreenTests.CrudSendsAllFields` | Parity |
| First scan shown after create | `POST /api/repo-groups` (`{ group, scan }`) | The scan report is printed after create | `RepoGroupsScreenTests.CreateShowsFirstScan` | Parity |
| Rescan Repos | `POST /api/repo-groups/{id}/rescan` | Rescan Repos: the full report; the CLI also prints `linkedRepos` and any extra list such as `dirtyCopies`, which the UI receives but does not show | `RepoGroupsScreenTests.RescanShowsFullReport` | Parity |
| Rescan remote updates and conflicts (WI-151) | `POST /api/repo-groups/{id}/rescan` (`remoteUpdates`, `remoteConflicts`: project, kind, masked old and new value, note) | Rescan Repos prints `Remote updated: ...` and `Remote conflict: ...` lines; the UI scan report lists the same notes | `ScanReportRemoteTests.CliRescanShowsRemoteUpdatesAndConflicts`, `repo-groups.component.spec.ts` (WI-151 TEST-029), `RepoGroupApiTests.RescanReportsRemoteUpdatesAndConflicts` | Parity |
| Repositories (add, edit, remove) | `GET/POST/PUT/DELETE /api/repos` | Repository Groups > Repositories: folder name, project, optional group; Remove Working Copy deletes the record, never the folder | `ReposScreenTests.AddEditRemove`, `ReposScreenTests.RemoveWorkingCopyMapsToRepoDelete` | Parity |
| Group detail (copies, holders, branch, base, ahead/behind, badges, cleanup errors) | `GET /api/repo-groups/{id}/details` | Details on a group; opening a copy prints its holders and cleanup state | `RepoResetIntegrationTests.DetailShowsHoldersAndCleanupErrors` | Parity |
| Reset Repository (preview, confirm) | `GET /api/repos/{id}/reset-preview`, `POST /api/repos/{id}/reset` | Reset Repository: preview, confirm, `confirmed` plus the Writes holders' `expectedFeatureIds`; a holders-changed warning previews and asks again | `RepoResetIntegrationTests.PreviewConfirmSendsExpectedIds`, `.ChangedHoldersAsksAgain` | Parity |
| Retry cleanup | `POST /api/repos/{id}/cleanup/retry` | Retry Cleanup; refused in the CLI while the copy has holders, as the UI does | `RepoResetIntegrationTests.RetryRefusedWithHolders` | Parity |
| - | `POST /api/repos/{id}/update` | Update from Remote on one copy: waiting status, then the result or the refusal; no "update all" and no UI button | `UpdateFromRemoteCliTests.ShowsWaitingThenResult`, `.ShowsRefusalText`, `RepoUpdateApiTests` | CLI adds |
| AI Assist (Repo) | `POST /api/assist/launch` | AI Assist on a repository | `AssistActionTests.AssistSendsNamesAndValues` | Parity |
| Lock / Unlock Repo Group in the group menu, Locked badge on the list, lock indicator and note on details (rc.1) | `POST /api/repo-groups/{id}/lock` (`{note?}`), `POST /api/repo-groups/{id}/unlock`, `GET /api/repo-groups` (`isLocked`), `GET /api/repo-groups/{id}/details` (`locked`, `lockNote`, `lockLabel`) | Group actions > Lock Repo Group (optional note in a pre-filled form) / Unlock Repo Group (confirmed); `[Locked]` on the list; the details title carries the lock label and note | `RepoGroupsMenuTests.LockAndUnlockCallEndpoints`, `RepoGroupsMenuTests.ListMarksLockedGroups`, `RepoGroupDetailScreenTests.LockedGroupShowsLockLineInTitle`, `RepoGroupLockApiTests.LockAndUnlockAreIdempotentAndLogged` | Parity |
| Local-only label and per-Feature merge roll-up (rc.1) | `GET /api/board`, `GET /api/features/{id}`, `GET /api/workitems/{id}` (`localOnly`, `localMergeStatus`) | Board card badge and Feature detail "Pull request: Local-only — no PR"; Work Item detail Feature line `Local-only — no PR` / `PR <url>`, merged state and "Features (n of m merged):" | `WorkItemDetailScreenTests.ShowsLocalOnlyLabelAndMergeRollUp`, `LocalOnlyCardTests.BoardBadgeNamesLocalOnlyCardsOnly`, `MixedWorkItemTests.LocalAndPrFeaturesEachReviewedOnTheirPath` | Parity |
| Merge Locally with preview, and Recheck merge (rc.1) | `POST /api/features/{id}/merge-locally` (`{confirmed, expectedCommit}`; unconfirmed answers 409 with the preview), `POST /api/features/{id}/merge-locally/recheck` | Card menu Merge Locally (offered from `canMergeLocally`): the preview as a Yes/No question, then the confirmed call with the previewed commit; Recheck merge on a local-only Feature in Approval | `CardMenuTests.MergeLocallyShowsPreviewThenConfirms`, `CardMenuTests.MergeLocallyDeclinedSendsNothingMore`, `CardMenuTests.RecheckMergeReportsWhatTheServiceFound`, `MergeLocallyApiTests.PreviewShowsRepoBranchBaseCommitAndMethod` | Parity |
| - | `POST /api/launch` (`{target, repoId}`) | Opening a copy on group details offers Open in VS Code / Open in Terminal | `RepoGroupDetailScreenTests.CopyOffersOpenActionsWithRepoId` | CLI adds |

## Agents

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Agents tab: list step agents | `GET /api/agents` | Agents > Agents (navigable list) | `AgentsScreenTests.AgentCrudAllFields` | Parity |
| Agents tab: create, edit step agent (name, system, model, thinking level, prompt, project, status, gated, skills, governance) | `POST /api/agents`, `PUT /api/agents/{id}` (sends `active:null`) | Agents > Agents > n / Edit; `EditFields` for the name, `EditText` for the prompt | `AgentsScreenTests.AgentCrudAllFields`, `AgentsScreenTests.StepAgentSendsNullActive` | Parity |
| Agents tab: delete step agent, in-use refusal | `DELETE /api/agents/{id}` | Agents > Agents > Delete (confirm, refusal shown in the service's words) | `AgentsScreenTests.DeleteInUseShowsRefusal` | Parity |
| Review agents tab: list, create, edit, delete (active instead of status and gated) | `GET/POST/PUT/DELETE /api/review-agents` (sends `status:null, gated:false`) | Agents > Review Agents | `AgentsScreenTests.ReviewAgentSendsNullStatusFalseGated` | Parity |
| Agent systems: list, Rescan | `GET /api/agent-systems`, `POST /api/agent-systems/scan` | Agents > Agent Systems > Rescan | `AgentSystemsScreenTests.RescanShowsSystems` | Parity |
| - (the UI cannot edit a system) | `PUT /api/agent-systems/{id}` | Agents > Agent Systems > View > Configure: executable, arguments, interactive arguments, model and level flags, and Active | `AgentSystemsScreenTests.ConfigurePutsActiveAndArgs`, `AgentSystemsConfigureIntegrationTests.CliPutEqualsApiGet` | CLI adds |
| `saveAgentSystem()` client method (no screen calls it) | `PUT /api/agent-systems/{id}` | Agents > Agent Systems > Configure (row above) | `AgentSystemsConfigureIntegrationTests.CliPutEqualsApiGet` | Unused by the UI |
| Agent systems: add model, add thinking level | `POST /api/agent-systems/{id}/models`, `POST /api/agent-systems/{id}/levels` | Agents > Agent Systems > View > Add model / Add thinking level | `AgentSystemsScreenTests.AddModelAndLevel` | Parity |
| Agent choice for Assist and conversations | `GET /api/agent-systems`, `GET /api/settings` | `AgentSelectionPrompt` (active systems, models, levels; last Assist agent, then built-in agent first) | `AgentSelectionPromptTests`, `HandoffUsesConfiguredSystemsTests.NoSupportedClientReadAtRuntime` | Parity |

## Library

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Library tabs: Skills, Standards, Architectures, Governance, Templates | `GET /api/library/{kind}` | Library > the five kinds (navigable list) | `LibraryScreenTests.FiveKindsCrud`, `LibraryScreenTests.MenuOffersFiveKindsAuthoringAndImports` | Parity |
| View an item | `GET /api/library/{kind}/{id}` | Library > kind > View (reads the service's current text) | `LibraryScreenTests.FiveKindsCrud` | Parity |
| Create, edit an item (name, content) | `POST /api/library/{kind}`, `PUT /api/library/{kind}/{id}` | Library > kind > n / Edit; `EditFields` for the name, `EditText` for the content, pre-filled when editing; service validation shown | `LibraryScreenTests.FiveKindsCrud`, `LibraryScreenTests.ValidationErrorShown` | Parity |
| Delete an item, in-use refusal | `DELETE /api/library/{kind}/{id}` | Library > kind > Delete (confirm; refusal in the service's words) | `LibraryScreenTests.DeleteInUseShowsRefusal` | Parity |
| Search box | - (client side) | `/` in a library list: every word must appear in the name or content | `LibraryScreenTests.SearchFilters` | Parity |
| Templates help | - | "Templates are project types" note on the Templates list (R4.12) | `LibraryScreenTests.TemplatesSayTheyAreProjectTypes` | Parity |
| - | `GET /api/library/skills/{id}` | Library > Skills > Run skill: interactive agent in this terminal with the current database text | `RunSkillTests.UsesCurrentDatabaseContent` | CLI adds |
| - | `POST /api/library/{kind}` | Library > Create Skill / Standard / Architecture / Project Type: conversation, then saved to the database (not the profile) | `CreateLibraryItemTests.SavesToDatabaseNotProfile` | CLI adds |
| Settings > Import v1 library | `POST /api/library/import-v1` (optional `{folder}`) | Library > Import Existing Library: folder pre-filled with the profile folder; keeping it sends no body; all counters, per-item outcomes and errors shown | `LibraryImportCliTests.FolderPromptDefaultsToProfile`, `LibraryImportCliTests.ShowsAllCounters`, `LibraryImportV1FolderApiTests` | Parity |
| - | `POST /api/library/import-v1` with `{folder}` | A chosen folder other than the profile (the UI always imports the profile) | `LibraryImportV1FolderApiTests.ChosenFolderImports` | CLI adds |
| Library import modal (GitHub URL) | `POST /api/library/import-repo` | Library > Import from URL; a non-GitHub URL shows the service's message naming GitHub | `LibraryImportCliTests.RepoCountersShownAsProvided`, `LibraryImportCliTests.NonGitHubUrlShowsServiceMessage`, `LibraryImportRepoApiTests` | Parity |
| Settings import buttons | as above | DevCraft Settings opens the same two imports through `CliScreens` (R8.5; the Settings entry is Phase 8) | `LibraryImportCliTests.SettingsOpensTheSameImports` | Parity |

## Situational Awareness

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Situational Awareness nav entry (People, Log entries, Summaries tabs) | - | Main menu > Situational Awareness: Manage People, Manage Log Entries, Manage Summaries, Situational Conversation, Back | `SituationConversationTests.ConversationShownWhenEnabled` | Parity |
| People: list, create, edit, delete (first and last name, email, cell and home phone, company, division, role, relationship, active, inactive date) | `GET/POST/PUT/DELETE /api/people` | Manage People: navigable list; `n`, Edit (pre-filled `EditFields`) and Delete | `SituationScreensTests.PeopleCrudAllFields`, `SituationScreensIntegrationTests.CliChangesEqualApiGetResults` | Parity |
| Log entries: list, create, edit, delete | `GET/POST/PUT/DELETE /api/sa-log` | Manage Log Entries: navigable list; `n` (type defaults to General), Edit and Delete | `SituationScreensTests.EntriesCrudSearchDateFilter`, `SituationScreensTests.EntryDefaultsGeneral`, `SituationClientTests.LogEntryFiltersBecomeQueryParameters` | Parity |
| - (the UI has no search or date filter) | `GET /api/sa-log?contains=&from=&to=` | `/` on the entries list: text and date range, sent as query parameters | `SituationScreensTests.EntriesCrudSearchDateFilter`, `SituationApiTests.GetLogEntries_ContainsAndDateRangeFilters` | CLI adds |
| Summarized state on entries and summaries ("Legacy (v1)" for rows a v1 summary covered) | `GET /api/sa-log`, `GET /api/summaries` (`legacySummarized`) | The rows show Yes, Legacy (v1) or blank | `SituationScreensTests.EntryShowsLegacyState`, `SituationScreensTests.SummaryShowsLegacyState` | Parity |
| Summaries list (140-character preview) | `GET /api/summaries` | Manage Summaries: navigable list with type, coverage and rolled-up state | `SituationScreensTests.SummaryShowsLegacyState`, `SituationApiTests.GetSummaries_ContainsAndRangeFilter` | Parity |
| - (the UI shows only a preview and cannot edit) | `GET /api/summaries`, `PUT /api/summaries/{id}` | View shows the full contents and coverage; Edit Contents saves the contents and keeps the stored type | `SituationScreensTests.SummaryViewShowsFullContents`, `SituationScreensTests.SummaryEditPutsContentsAndKeepsType`, `SituationClientTests.SummaryPutSendsContentsAndStoredType` | CLI adds |
| Summary Sources drill-down | `GET /api/sa-log?summaryId=`, `GET /api/summaries?summaryId=` | Sources on a summary lists the entries or summaries it rolled up | `SituationScreensTests.SummarySourcesDrillDown`, `SituationApiTests.GetLogEntries_SummaryIdFilter_ListsSources` | Parity |
| Summarize per level, then follow the run | `POST /api/situation/summarize`, `GET /api/runs/{id}` | Manage Summaries > `n`: pick a level of the configured scale, then poll the run until it reports; "nothing to summarize" and "already running" are normal answers | `SummarizeFollowTests.PollsUntilReported`, `SummarizeFollowTests.NothingToSummarize`, `SummarizeFollowTests.AlreadyRunningIsNormalAnswer`, `SummarizeFollowTests.LevelsComeFromTheConfiguredScale`, `SituationClientTests.SummarizeReadsAcceptedAndNothing` | Parity |
| - | `GET /api/runs` | A summary's view shows the latest summarize run status for its level (the list does not) | `SituationScreensTests.SummaryLatestRunStatusForLevel`, `SituationScreensTests.SummaryLatestRunStatusSaysNoRecentRun` | CLI adds |
| AI Assist (Situation, Person, Log entry, Summary) | `POST /api/assist/launch` | AI Assist on each screen and row | `SituationAssistTests.AssistOnSituationPersonEntrySummarySendsTargetAndNames` | Parity |
| - | `GET /api/people`, `GET /api/sa-log`, `GET /api/summaries` | Situational Conversation: an interactive agent whose prompt is built from API data (only when situational awareness is enabled; no file or MongoDB instructions) | `SituationConversationTests.ConversationPromptComesFromApiData`, `SituationConversationTests.ConversationHiddenWhenDisabled`, `SituationalGuidanceTests.NoFileOrMongoTextInAnyPrompt` | CLI adds |

## Settings

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Settings > AppConfig.json form (General, Database, Automation, WorkItem Init agent, Summary agent, Git, Shell & situation) | `GET /api/settings`, `PUT /api/settings` | DevCraft Settings > Edit Settings: one pre-filled `EditFields` form per UI group. Save re-reads the settings as a `JsonObject`, applies only the edited paths and PUTs the whole object (AN-08) | `SettingsFormTests.AllSpecFieldsPresentAndPrefilled`, `SettingsFormTests.GroupsMirrorTheUi`, `SettingsSaveTests.UnshownKeysSurviveSave`, `SettingsSaveTests.OnlyEditedPathChanges`, `SettingsSaveTests.ConcurrentServiceWriteSurvivesSave`, `SettingsSaveIntegrationTests.SavedFileEqualsOriginalExceptEditedPath` | Parity |
| Database connection string field | `PUT /api/settings` | The password is masked on display; the stored value is sent unchanged unless edited | `SettingsSaveTests.ConnectionPasswordMasked`, `SettingsSaveTests.UneditedConnectionSentUnchanged` | Parity |
| "Restart the service to apply" notice | - | Names each edited restart field (data folder with the token and database warning, AN-09) and offers to stop and start the service. Live fields are not named | `SettingsSaveTests.RestartFieldsNamed`, `SettingsSaveTests.DataFolderNamedAsRestart`, `SettingsSaveTests.LiveFieldsNotFlagged` | CLI adds |
| Reload button | `GET /api/settings` | Each group form loads fresh settings when opened | `SettingsSaveTests.OnlyEditedPathChanges` | Parity |
| Service: Install, Start, Stop, Uninstall, Refresh (state) | service manager (UI through the service) | DevCraft Settings > Service Control, through `ServiceManagerFactory` as `devcraft service` does; Uninstall asks first | `ServiceControlScreenTests.InstallStartStopUninstallStatusDelegate`, `ServiceControlScreenTests.UninstallDeclinedDoesNothing` | Parity |
| Health indicator details | `GET /api/health` | Service Control > Show status and health: status, version, URL, data folder, settings file | `ServiceControlScreenTests.HealthShown`, `ServiceControlScreenTests.HealthUnreachableIsReportedNotRecovered` | Parity |
| Service log dialog: date, level, text, sort, direction, paging, detail | `GET /api/service-log/dates`, `GET /api/service-log` | DevCraft Settings > Service Log: date picker, filter form (level exact), `t` reverses order, paging (page size capped at 500), Enter opens the detail | `ServiceLogBrowserTests.DateLevelTextSortPaging`, `ServiceLogBrowserTests.PageSizeCappedAt500`, `ServiceLogBrowserTests.DetailView`, `ServiceLogBrowserTests.ApiReferenceHasNoCategoryParam` (Core) | Parity |
| Rescan agents | `POST /api/agent-systems/scan` | DevCraft Settings > Rescan Agents: `Found: a, b · Missing: c`, as the UI shows it | `SettingsAdminTests.RescansCallEndpoints` | Parity |
| Rescan terminals, window-close capability (beta.13) | `GET /api/terminals` (discovers on every call; each terminal has `close`, and from rc.1 `folderSupported` and `message`) | DevCraft Settings > Rescan Terminals and VS Code: installed terminals, platform default and selection; terminals whose window may stay open, or that Open in Terminal cannot use, are labelled | `SettingsAdminTests.RescansCallEndpoints`, `TerminalSettingsCliTests.RescanTerminals_LabelsWindowsThatMayStayOpen`, `EditorSettingsCliTests.RescanListsEditorsAndFolderSupport` | Parity |
| Open in VS Code install, Rescan (rc.1) | `GET /api/editors` (discovers on every call; a saved install no longer found is listed as not found), `PUT /api/settings` (`editor.vsCode.id`, refused when not detected) | DevCraft Settings > Rescan Terminals and VS Code lists the installs or the none-found message; Edit Settings > Shell & situation names the installs above the "Open in VS Code install id" field and shows the service's refusal | `EditorSettingsCliTests.RescanWithNoVsCodeShowsTheServiceMessage`, `EditorSettingsCliTests.EditorFieldListsInstallsAndSavesChoice`, `EditorSettingsCliTests.RefusedEditorChoiceShowsTheServiceReason`, `EditorsApiTests.RescanReturnsItemsWithMessages` | CLI differs |
| Library > Import library from DevCraft 1.x; Import from URL | Library import endpoints (Phase 6) | DevCraft Settings > Import Existing Library and Import Library from URL, through the `CliScreens.ImportLibraryFolder` and `ImportLibraryUrl` hooks wired by Phase 6 | `SettingsAdminTests.ImportsReachableFromSettings` | Parity |
| Situational awareness > Import from DevCraft 1.x (confirm, then the counters including the legacy ones) | `POST /api/situation/import-v1` | DevCraft Settings > Import Situational Awareness Logs (`SituationImportScreen` through `CliScreens.ImportSituationLogs`): the full report, including legacy-marked and backfilled counts | `SettingsAdminTests.ImportsReachableFromSettings`, `SituationImportCliTests.ShowsFullReportUnderSettings`, `V1SituationImportApiTests.ReportHasAllCounters` | Parity |
| Trello watchers: Connect (API key, authorize page, wait) | `POST /api/trello/connect`, `GET /api/trello/connection` | DevCraft Settings > Trello > Connect: optional 32-character key in an `EditFields` form, prints `authorizeUrl` and opens the default browser (`IBrowserLauncher`), polls every 2 s for up to 10 minutes, Esc cancels | `TrelloScreenTests.ConnectOpensBrowserAndPolls`, `TrelloScreenTests.PollTimesOutAfterTenMinutes`, `TrelloScreenTests.CancelStops`, `TrelloScreenTests.ReconnectWaitsForTheNewAccount` | Parity |
| Trello watchers: table, Remove | `GET /api/watchers/trello`, `DELETE /api/watchers/trello/{id}` | Trello > Watchers: navigable list with run status and the failed-card label note; open a row to remove it after the UI's confirmation | `TrelloScreenTests.RemoveConfirms`, `TrelloScreenTests.RemoveDeclinedKeepsWatcher` | Parity |
| Trello watchers: Add a watcher wizard | `GET /api/trello/boards`, `GET /api/trello/boards/{id}/lists`, `POST /api/watchers/trello` | Trello > Add watcher: board, intake list, imported list (never the intake list), interval and Auto Ready form; Auto Ready shows the UI's warning verbatim and asks first | `TrelloScreenTests.AddWatcherShowsAutoReadyWarning`, `TrelloScreenTests.AutoReadyDeclinedAddsNothing`, `TrelloScreenTests.IntervalOutOfRangeReopensForm` | Parity |
| Trello watchers: Poll now | `POST /api/watchers/trello/poll` | Trello > Poll watchers now: prints each watcher's refreshed status | `TrelloScreenTests.PollNow` | Parity |
| API token (browser only) | - | The CLI reads the token file itself | `DevCraftApiConnectionTests` | Visual only |
| (none) | - | DevCraft Settings > Edit Soul (soul.md answers; no longer edits the default agent) | `SettingsAdminTests.EditSoulStillAvailable`, `SoulEditCommandTests` | CLI adds |
| (none) | - | No Settings screen writes the profile `configure.json` situation, feature type, Git tooling or supported client keys, or the soul's default agent | `NoDuplicateSettingsStoreTests.NoCliScreenWritesProfileConfigureJson`, `NoDuplicateSettingsStoreTests.NoCliSourceWritesTheListedProfileKeys` | Parity |

## Agent instructions

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| `/settings/agent-instructions`: instructions text, MCP JSON, Codex TOML, copy buttons | `GET /api/agent-instructions` | DevCraft Settings > Desktop Agent Instructions: prints all three; each can be written to a file the operator names (asks before replacing) | `SettingsAdminTests.DesktopInstructionsShownAndWritable`, `SettingsAdminTests.ExistingFileNotOverwrittenWithoutConsent` | CLI differs |

## DevCraft Manager

Settings > DevCraft Manager panel (`data-panel="manager"`) and DevCraft Settings > DevCraft Manager (`ManagerScreen`), both
driven by `/api/manager/*` (WI-128 R2, R5 to R7, R9, R25a).

Operator-approval actions for agents (R9): **Connect**, **Disconnect**, **a Manager URL change** and **the remote
directives opt-in** are operator-approval actions. `/api/manager` is in the API reference's approval list
(`ApiReferenceWriter.ApprovalPrefixes`), which marks its write routes (`PUT`, `POST`, `DELETE`) ask-first, so an
agent asks the operator before calling any of them. The read routes (`GET /api/manager/settings` and
`GET /api/manager/status`, and WI-151's `GET /api/manager/held` and `GET /api/manager/completeness`) need no approval;
`GET /api/manager/resend-candidates` reads Manager's own data, so agents ask first.

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Manager panel: status block (connection, account, server, installation name and key, last push and pull, next attempt, pending directives, remote directives here and in Manager, held records with reasons, capability warning, redacted last error) | `GET /api/manager/status` | DevCraft Settings > DevCraft Manager: the status in the menu title, with the UI's labels ("Disconnected by Manager", "Disabled by Manager"), and the same fields as status lines, held records with "Manager requires a remote repo URL (WI-129)" | `ManagerScreenTests.StatusInTitleAndLines`, `ManagerScreenTests.StatusLabelsMatchTheUiPanel` | Parity |
| Manager panel: "This service does not support Manager" on a 404 | `GET /api/manager/status` | The same message, and the screen closes | `ManagerScreenTests.OlderServiceSaysManagerIsNotSupported` | Parity |
| Manager panel: use-default toggle (shows `https://manage.xelseor.com`), URL field when off, client ID override, interval, installation name, Save; the service's validation error shown | `GET /api/manager/settings`, `PUT /api/manager/settings` | DevCraft Manager > Edit settings: one pre-filled `EditFields` form (the default server in its title); only changed fields are sent; a URL change asks first (operator-approval action); a 400 shows the service's error and reopens the form with the entered values | `ManagerScreenTests.EditSettingsUsesPrefilledFormAndSendsOnlyChanges`, `ManagerScreenTests.UrlChangeAsksFirstAndSaysToConnectAgain`, `ManagerScreenTests.UrlChangeDeclinedSendsNothing`, `ManagerScreenTests.InvalidUrlShowsTheServiceErrorAndReopensTheFormWithTheEnteredValues`, `ManagerScreenTests.BadIntervalIsCaughtBeforeSending` | Parity |
| Manager panel: remote directives opt-in with the warning (remote instructions reach agents; a remote Run on a gated step opens a terminal on this machine) | `PUT /api/manager/settings` (`directivesEnabled`) | DevCraft Manager > Remote directives (opt-in): asks with the UI's warning verbatim (shown once) before turning it on; turning it off asks too (operator-approval action) | `ManagerScreenTests.DirectivesOptInShowsTheUiWarningAndAsks`, `ManagerScreenTests.DirectivesOptInDeclinedSendsNothing`, `ManagerScreenTests.DirectivesOptOutSendsFalse` | Parity |
| Manager panel: Connect (opens `authorizeUrl` in the browser, status follows by `manager` events) | `POST /api/manager/connect`, `GET /api/manager/status` | DevCraft Manager > Connect: prints `authorizeUrl`, opens the default browser (`IBrowserLauncher`) and polls the status every 2 s for up to 10 minutes with the sign-in wait shared with Trello (`SignInWait`); Esc cancels; a failed sign-in prints the service's error (operator-approval action) | `ManagerScreenTests.ConnectOpensBrowserAndWaitsWithTheSharedSignInWait`, `ManagerScreenTests.ConnectStopsWaitingWhenTheSignInFails`, `ManagerScreenTests.ConnectRefusedOpensNothing`, `ManagerScreenTests.ConnectWaitIsCancellable`, `ManagerScreenTests.ConnectReportsTheServiceTimeoutWhenThePreviousConnectionIsRestored`, `ManagerScreenTests.ConnectTimeoutRereadsTheStatusBeforeReporting` | CLI differs |
| Manager panel: Disconnect (asks first) | `DELETE /api/manager/connection` | DevCraft Manager > Disconnect through `session.Confirm`; prints the service's warning when Manager was not told (operator-approval action) | `ManagerScreenTests.DisconnectConfirmsFirst`, `ManagerScreenTests.DisconnectDeclinedSendsNothing` | Parity |
| Manager panel: Sync Now | `POST /api/manager/sync` | DevCraft Manager > Sync now | `ManagerScreenTests.SyncNowPostsSync` | Parity |
| Manager panel: Reconcile (disabled with a reason until Manager publishes `safe-full-sync`) | `POST /api/manager/reconcile` | DevCraft Manager > Reconcile: without the capability prints the UI's reason and sends nothing; with it, posts and prints any refusal | `ManagerScreenTests.ReconcileWithoutCapabilityExplainsAndSendsNothing`, `ManagerScreenTests.ReconcileWithCapabilityPostsAndShowsARefusal` | Parity |
| Manager panel: live refresh | `GET /api/events` (kind `manager`) | Refreshed on entry and after every action, as elsewhere in the CLI (AN-24) | `ManagerScreenTests.StatusInTitleAndLines` | CLI differs |
| Manager panel: "Last sync" Complete, Partial (with the reason) or Failed, apart from the connection status; records kept on this computer (WI-151 R19) | `GET /api/manager/status` (`lastCycleOutcome`, `lastCycleReason`, `excludedRecordCount`) | DevCraft Manager status lines "Last sync: Partial - ..." and "Kept on this computer (local-only): n" | `ManagerDiagnosticsCliTests.CliShowsPartialDistinctFromConnectedAndFailure` | Parity |
| Manager panel: completeness table per type and per Project (WI-151 R21) | `GET /api/manager/completeness` | DevCraft Manager > Completeness: one line per type and per Project | `ManagerDiagnosticsCliTests.CompletenessIsShownPerTypeAndProject` | Parity |
| Manager panel: held list, searchable, paged, with Retry, Retry Project and Retry all, each confirmed (WI-151 R19, R20) | `GET /api/manager/held`, `POST /api/manager/held/retry` | DevCraft Manager > Held records: pages with Next and First page, a pre-filled filter form (type, kind, reason, text), Retry one record, a Project's or all, each confirmed once | `ManagerDiagnosticsCliTests.CliShowsPartialAndPagesHeldList`, `ManagerDiagnosticsCliTests.CliRetryAndResendConfirmAndCallApi`, `ManagerDiagnosticsCliTests.DecliningSendsNothing` | Parity |
| Manager panel: "Records Manager is missing": Check Manager's inventory only when asked, then Resend, confirmed (WI-151 R11) | `GET /api/manager/resend-candidates` (ask first for agents), `POST /api/manager/resend` | DevCraft Manager > Resend records: records Manager is missing, or every record of a Project, each confirmed once | `ManagerDiagnosticsCliTests.CliRetryAndResendConfirmAndCallApi`, `ManagerDiagnosticsCliTests.DecliningSendsNothing` | CLI differs |
| (agents) operator approval before any Manager change | every `/api/manager` write route (`PUT`, `POST`, `DELETE`); reads need none | The API reference marks the `/api/manager` write routes ask-first | `ApiReferenceApprovalTests.ManagerRoutesAskFirst` | Parity |

## DevCraft Announce

Settings > DevCraft Announce panel (`data-panel="announce"`, above the AppConfig form) and DevCraft Settings > DevCraft
Announce (`AnnounceScreen`), both through the service (WI-140 R9.3 to R9.5). Neither client speaks; the service does.
There are no voice, rate, volume, pitch or language controls in either.

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Announce panel: "Speak status changes" toggle; re-reads settings and saves only `announce.enabled`; no restart notice | `GET /api/settings`, `PUT /api/settings` (`announce.enabled`) | DevCraft Announce > Turn Announce on or off: the settings editor's pre-filled yes/no form for the "DevCraft Announce" group (re-reads before saving; not a restart field) | `AnnounceCliTests.AnnounceEnabled_IsYesNo_NotRestart`, `AnnounceCliTests.Save_OnlyAnnouncePathChanges_NoRestartOffer`, `AnnounceCliTests.EditChoice_OpensPrefilledForm` | Parity |
| Announce panel: Test Announcement (disabled while Unavailable; a 409 shows the service's reason and guidance) | `POST /api/announce/test` | DevCraft Announce > Test Announcement: queues the test; while Unavailable shows the guidance and sends nothing | `AnnounceCliTests.TestAction_Available_QueuesTest`, `AnnounceCliTests.TestAction_Unavailable_ShowsGuidanceNoCall` | Parity |
| Announce panel: read-only status (on/off, backend, Unavailable / Detected / Verified in words, reason, guidance, last error); refreshes on the `announce` event | `GET /api/announce/status` | DevCraft Announce: the same fields as status lines, on or off in the menu title, the same availability wording | `AnnounceCliTests.ShowsStatusGuidanceAndActions`, `AnnounceCliTests.DetectedAndVerified_AreWordedDistinctly` | Parity |

## Automatic merge

Both clients show the service's own sentences for the automatic merge status; `tests/fixtures/auto-merge-display.json` is
read by both suites.

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Settings > Automatic merge panel (`data-panel="auto-merge"`): the master switch, saved at once, with the reason when the save fails | `GET /api/settings`, `PUT /api/settings/auto-merge` | DevCraft Settings > Edit Settings > Automation: the pre-filled "Automatic merge master switch" yes/no field, saved by its own call | `AutoMergeCliTests.TheMasterSwitchAloneSkipsTheGeneralSave`, `AutoMergeCliTests.AFailedMasterSwitchIsReported` | Parity |
| Project form: "Merge finished Features of this project automatically", saved at once | `PUT /api/projects/{id}/auto-merge` | Projects > a project > Automatic Merge: a pre-filled yes/no form | `AutoMergeCliTests.TheProjectSwitchIsAPrefilledFormWithItsOwnCall` | Parity |
| Project form: "Sync without a remote", saved at once, with the reason when the save fails (WI-151 R15) | `PUT /api/projects/{id}/sync-without-remote` | Projects > a project > Edit: the pre-filled "Sync without a remote" yes/no field, saved by its own call | `SyncWithoutRemoteCliTests.CliEditFormPrefillsAndSavesSwitch` | Parity |
| Agents tab: role Step or Build & Test; a Build & Test agent has no status and no gate | `GET /api/agents`, `POST /api/agents`, `PUT /api/agents/{id}` (`role`; omitted keeps it) | Agents > Agents > n / Edit: "Build & Test" beside the statuses | `AgentsScreenTests.ABuildTestAgentSendsItsRoleAndNoGate` | Parity |
| Feature details > Build & Test (`data-panel="validation"`): the result, the tested commits, each command with its exit code, time and log; also after completion | `GET /api/features/{id}` (`validation`) | Feature details: the same lines, from `tests/fixtures/validation-display.json` | `AutoMergeCliTests.DetailShowsTheBuildAndTestEvidence` | Parity |
| Board card badge and Feature details panel: the status, the state of the switches and every reason | `GET /api/board`, `GET /api/features/{id}` | Board row badge and Feature details: the same sentences | `AutoMergeCliTests.BoardAndDetailShowTheServersText` | Parity |

## Disposition of existing CLI commands and menu actions

Confirmed in Clarification C2. Anything not listed defaults to "kept, adapted to the service".

| Existing | Disposition | New location or message |
|---|---|---|
| `devcraft mcp` | Kept | Unchanged; stdout carries only protocol frames |
| `devcraft service ...` | Kept | Unchanged |
| `devcraft migrate` | Kept | Unchanged; the only path that writes the database directly. Stop the service before running it |
| `devcraft` (no argument) | Adapted | Probes the service, resolves scope, opens the new main menu; no `.devcraft` setup |
| `devcraft -force` | Kept | Repository `.devcraft` repair only |
| Startup service hint (`ServiceHint`) | Superseded | The service recovery menu (status, install or start, retry, settings, exit) |
| `devcraft feature list`, Features menu | Adapted | Board |
| `devcraft feature new` | Superseded | Prints "Create work items from Work Items > Create Work Item (or the UI)" and exits 0 |
| Feature storage selection, legacy feature index | Superseded | Existing files are left alone |
| Commit Code, Switch and Pull, Create Branch, Merge From | Kept | Feature card actions on the working copy |
| Start a feature conversation, open feature directory | Kept, adapted | Conversation with database context; Open working copy |
| Project Management actions (discovery, design, theme, setup, Create Project, constitution import, Infer Project Details) | Adapted | Projects; the legacy menu is removed and the flows write Project fields through the API |
| Project Management > Remove Working Copy | Adapted | Repository Groups > Repositories > Remove Working Copy (deletes the repository record; the folder is kept) |
| Edit Soul | Kept | DevCraft Settings |
| Create Skill, Standard, Architecture, Project Type | Adapted | Library > Create ...; the conversation writes a temporary file that is saved through `POST /api/library/{kind}` |
| Git tooling, supported clients, situation setup | Superseded | DevCraft Settings and Agents > Agent Systems |
| `devcraft list [category]` | Adapted | Reads `GET /api/library/{kind}`: skills, standards, architectures, governance, templates (titled Project Types); feature-storage and clients now get the unknown-category error |
| `devcraft merge` | Superseded | Prints "Import library content under Library > Import Existing Library" and exits 0 |
| `devcraft select-agent` | Superseded | Prints "Configure agents under Agents > Agent Systems" and exits 0 |
| Supported terminal clients (`SupportedClients`, incl. GitHub Copilot) | Superseded | Agents > Agent Systems. Copilot users lose the legacy client: the agent system scanner knows Claude Code and Codex only, and there is no route to create a system |
| Logging menu (add, view and compress entries in the profile situation files) | Adapted | Situational Awareness > Manage Log Entries through `/api/sa-log`; compression is replaced by Summarize under Manage Summaries. The profile `situation/*.json` files are only read by `devcraft migrate` and the v1 import |
| Situational Conversation menu | Kept, adapted | Situational Awareness > Situational Conversation; the prompt is built from API data and the entry is shown only while situational awareness is enabled |
| Skills menu (run a profile skill) | Adapted | Library > Skills > Run skill, with the current database text. The legacy `DevCraftMenuCommand` that still holds this menu is not reachable from `devcraft` |
| Configure DevCraft menu | Removed | DevCraft Settings (Package 8); the profile `configure.json` stays on disk untouched |
| Add DevCraft To Desktop Agent | Adapted | DevCraft Settings > Desktop Agent Instructions, built by the service |
| Configure DevCraft > Import Settings (agent launch) | Superseded | DevCraft Settings > Import Existing Library |
