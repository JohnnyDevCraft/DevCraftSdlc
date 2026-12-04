# CLI and UI Parity Inventory (2.0.0-beta.12)

Every UI route, control and API call, its CLI equivalent and the test that covers it (R9.1), and the disposition of
every existing CLI command and menu action (R9.2). Seeded from Research Topic 2; each package fills in its own
section.

Status values:

- **Parity**: the CLI does what the UI does.
- **CLI adds**: the CLI does more than the UI (the card asked for it and the API already supports it).
- **CLI differs**: same data and rules, different interaction.
- **Visual only**: a presentation difference with no CLI equivalent needed.

## Foundation

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Browser token field | bearer token on every `/api` call | `DevCraftApiConnection` reads `<DataFolder>/api-token` on every call and redacts it | `DevCraftApiConnectionTests`, `CliServiceIntegrationTests.AuthenticatesWithTokenFile` | Visual only |
| Health indicator (every 10 s) | `GET /api/health` | Probed at startup; data folder checked against the token's folder; unreachable at any time opens the recovery menu | `ServiceUnavailableMenuTests`, `CliServiceIntegrationTests.DataFolderMismatchShowsRecovery` | CLI differs |
| Live refresh | `GET /api/events` (Server-Sent Events) | The CLI does not subscribe; it refreshes on demand (`r`, F5), on screen entry and after each action (AN-24) | `NavigableListTests` | CLI differs |
| App navigation (routes) | - | Main menu: Board, Work Items, Projects, Repository Groups, Agents, Library, Situational Awareness, DevCraft Settings, Exit | `MainMenuTests.OrderMatchesSpec` | Parity |
| - | `GET /api/repo-groups`, `GET /api/repos`, `GET /api/projects` | Launch scope from the repository root; header shows `Scope: <Project>` or `Scope: Global` | `ScopeResolverTests`, `LaunchScopeServiceTests`, `CliLogoScopeTests` | CLI adds |
| AI Assist buttons (Feature, Work Item, Project, Repo, Situation, Person, Log entry, Summary) | `POST /api/assist/launch` | `AssistAction` from each screen: question, then agent system name, model and level values | `AssistActionTests.AssistSendsNamesAndValues` | Parity |

## Board

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Kanban columns | `GET /api/board` | Board is one list in column order, not columns | `BoardScreenTests.ShowsBadges` | Visual only |
| Feature card (name, status, project, work item) | `GET /api/board` | One `NavigateList` row per card: name, status, project, work item | `BoardScreenTests.ShowsBadges`, `FeatureCommandTests.ListReadsApi` | Parity |
| Card badges (Running, Run requested, Waiting for operator, Waiting for a working copy, No agent, Waiting for a slot) | `GET /api/board` | The same six badges and words on the row | `BoardScreenTests.ShowsBadges` | Parity |
| Show closed toggle | `GET /api/board?includeClosed=true` | `t` shows or hides Complete and Canceled | `BoardScreenTests.ClosedToggleRefetchesWithIncludeClosed` | Parity |
| Project and work item filters | (client-side) | `/` filters by project or work item, inside the launch scope | `BoardScreenTests.ProjectFilterStaysInsideScope`, `BoardScreenTests.WorkItemFilter` | Parity |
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
| - | - | Card menu > Open working copy | `FeatureConversationTests.OpenWorkingCopyReplacesOpenFeatureDirectory` | CLI adds |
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
| Release copy, Make safe and release | `POST /api/features/{id}/release-copy`, `POST /api/features/{id}/make-safe-release` | Detail > Release a Feature's working copy, same confirmations | `WorkItemDetailAndActionsTests.CancelAndReleaseUseTheUiConfirmations` | Parity |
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
| Rescan Repos | `POST /api/repo-groups/{id}/rescan` | Rescan Repos: the full report, including `linkedRepos` and any extra list such as `dirtyCopies` | `RepoGroupsScreenTests.RescanShowsFullReport` | CLI adds |
| Repositories (add, edit, remove) | `GET/POST/PUT/DELETE /api/repos` | Repository Groups > Repositories: folder name, project, optional group; Remove Working Copy deletes the record, never the folder | `ReposScreenTests.AddEditRemove`, `ReposScreenTests.RemoveWorkingCopyMapsToRepoDelete` | Parity |
| Group detail (copies, holders, branch, base, ahead/behind, badges, cleanup errors) | `GET /api/repo-groups/{id}/details` | Details on a group; opening a copy prints its holders and cleanup state | `RepoResetIntegrationTests.DetailShowsHoldersAndCleanupErrors` | Parity |
| Reset Repository (preview, confirm) | `GET /api/repos/{id}/reset-preview`, `POST /api/repos/{id}/reset` | Reset Repository: preview, confirm, `confirmed` plus the Writes holders' `expectedFeatureIds`; a holders-changed warning previews and asks again | `RepoResetIntegrationTests.PreviewConfirmSendsExpectedIds`, `.ChangedHoldersAsksAgain` | Parity |
| Retry cleanup | `POST /api/repos/{id}/cleanup/retry` | Retry Cleanup; refused in the CLI while the copy has holders, as the UI does | `RepoResetIntegrationTests.RetryRefusedWithHolders` | Parity |
| - | `POST /api/repos/{id}/update` | Update from Remote on one copy: waiting status, then the result or the refusal; no "update all" and no UI button | `UpdateFromRemoteCliTests.ShowsWaitingThenResult`, `.ShowsRefusalText`, `RepoUpdateApiTests` | CLI adds |
| AI Assist (Repo) | `POST /api/assist/launch` | AI Assist on a repository | `AssistActionTests.AssistSendsNamesAndValues` | Parity |

## Agents

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Agents tab: list step agents | `GET /api/agents` | Agents > Agents (navigable list) | `AgentsScreenTests.AgentCrudAllFields` | Parity |
| Agents tab: create, edit step agent (name, system, model, thinking level, prompt, project, status, gated, skills, governance) | `POST /api/agents`, `PUT /api/agents/{id}` (sends `active:null`) | Agents > Agents > n / Edit; `EditFields` for the name, `EditText` for the prompt | `AgentsScreenTests.AgentCrudAllFields`, `AgentsScreenTests.StepAgentSendsNullActive` | Parity |
| Agents tab: delete step agent, in-use refusal | `DELETE /api/agents/{id}` | Agents > Agents > Delete (confirm, refusal shown in the service's words) | `AgentsScreenTests.DeleteInUseShowsRefusal` | Parity |
| Review agents tab: list, create, edit, delete (active instead of status and gated) | `GET/POST/PUT/DELETE /api/review-agents` (sends `status:null, gated:false`) | Agents > Review Agents | `AgentsScreenTests.ReviewAgentSendsNullStatusFalseGated` | Parity |
| Agent systems: list, Rescan | `GET /api/agent-systems`, `POST /api/agent-systems/scan` | Agents > Agent Systems > Rescan | `AgentSystemsScreenTests.RescanShowsSystems` | Parity |
| Agent systems: edit executable, arguments, interactive arguments, model and level flags | `PUT /api/agent-systems/{id}` | Agents > Agent Systems > View > Configure | `AgentSystemsScreenTests.ConfigurePutsActiveAndArgs`, `AgentSystemsConfigureIntegrationTests.CliPutEqualsApiGet` | Parity |
| - | `PUT /api/agent-systems/{id}` with `active` | Agents > Agent Systems > Configure asks Active (the UI has no Active control) | `AgentSystemsScreenTests.ConfigurePutsActiveAndArgs` | CLI adds |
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

## Settings

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|
| Settings > AppConfig.json form (General, Database, Automation, WorkItem Init agent, Summary agent, Git, Shell & situation) | `GET /api/settings`, `PUT /api/settings` | DevCraft Settings > Edit Settings: one pre-filled `EditFields` form per UI group. Save re-reads the settings as a `JsonObject`, applies only the edited paths and PUTs the whole object (AN-08) | `SettingsFormTests.AllSpecFieldsPresentAndPrefilled`, `SettingsFormTests.GroupsMirrorTheUi`, `SettingsSaveTests.UnshownKeysSurviveSave`, `SettingsSaveTests.OnlyEditedPathChanges`, `SettingsSaveTests.ConcurrentServiceWriteSurvivesSave`, `SettingsSaveIntegrationTests.SavedFileEqualsOriginalExceptEditedPath` | Parity |
| Database connection string field | `PUT /api/settings` | The password is masked on display; the stored value is sent unchanged unless edited | `SettingsSaveTests.ConnectionPasswordMasked`, `SettingsSaveTests.UneditedConnectionSentUnchanged` | Parity |
| "Restart the service to apply" notice | - | Names each edited restart field (data folder with the token and database warning, AN-09) and offers to stop and start the service. Live fields are not named | `SettingsSaveTests.RestartFieldsNamed`, `SettingsSaveTests.DataFolderNamedAsRestart`, `SettingsSaveTests.LiveFieldsNotFlagged` | CLI adds |
| Reload button | `GET /api/settings` | Each group form loads fresh settings when opened | `SettingsSaveTests.OnlyEditedPathChanges` | Parity |
| Service: Install, Start, Stop, Uninstall, Refresh (state) | service manager (UI through the service) | DevCraft Settings > Service Control, through `ServiceManagerFactory` as `devcraft service` does; Uninstall asks first | `ServiceControlScreenTests.InstallStartStopUninstallStatusDelegate`, `ServiceControlScreenTests.UninstallDeclinedDoesNothing` | Parity |
| Health indicator details | `GET /api/health` | Service Control > Show status and health: status, version, URL, data folder, settings file | `ServiceControlScreenTests.HealthShown`, `ServiceControlScreenTests.HealthUnreachableIsReportedNotRecovered` | Parity |
| Service log dialog: date, level, text, sort, direction, paging, detail | `GET /api/service-log/dates`, `GET /api/service-log` | DevCraft Settings > Service Log: date picker, filter form (level exact), `t` reverses order, paging (page size capped at 500), Enter opens the detail | `ServiceLogBrowserTests.DateLevelTextSortPaging`, `ServiceLogBrowserTests.PageSizeCappedAt500`, `ServiceLogBrowserTests.DetailView`, `ApiReferenceHasNoCategoryParam` (Core) | Parity |
| Rescan agents | `POST /api/agent-systems/scan` | DevCraft Settings > Rescan Agents: `Found: a, b · Missing: c`, as the UI shows it | `SettingsAdminTests.RescansCallEndpoints` | Parity |
| Rescan terminals | `GET /api/terminals` (discovers on every call) | DevCraft Settings > Rescan Terminals: installed terminals, platform default and selection | `SettingsAdminTests.RescansCallEndpoints` | Parity |
| Library > Import library from DevCraft 1.x; Import from URL | Library import endpoints (Phase 6) | DevCraft Settings > Import Existing Library and Import Library from URL, through the `CliScreens.ImportLibraryFolder` and `ImportLibraryUrl` hooks wired by Phase 6 | `SettingsAdminTests.ImportsReachableFromSettings` | Parity |
| Situational awareness > Import from DevCraft 1.x | Situational import endpoint (Phase 7) | DevCraft Settings > Import Situational Awareness Logs, through the `CliScreens.ImportSituationLogs` hook wired by Phase 7 | `SettingsAdminTests.ImportsReachableFromSettings` | Parity |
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

## Disposition of existing CLI commands and menu actions

Confirmed in Clarification C2. Anything not listed defaults to "kept, adapted to the service".

| Existing | Disposition | New location or message |
|---|---|---|
| `devcraft mcp` | Kept | Unchanged; stdout carries only protocol frames |
| `devcraft service ...` | Kept | Unchanged |
| `devcraft migrate` | Kept | Unchanged; the only path that writes the database directly |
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
| Configure DevCraft menu | Removed | DevCraft Settings (Package 8); the profile `configure.json` stays on disk untouched |
| Add DevCraft To Desktop Agent | Adapted | DevCraft Settings > Desktop Agent Instructions, built by the service |
| Configure DevCraft > Import Settings (agent launch) | Superseded | DevCraft Settings > Import Existing Library |
