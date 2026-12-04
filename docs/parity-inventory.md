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
| Kanban columns | `GET /api/board` | - | - | Visual only |

## Feature detail

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

## Work Items

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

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

## Library

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

## Situational Awareness

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

## Settings

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

## Agent instructions

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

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
| `devcraft feature new` | Superseded | Work Items > Create Work Item |
| Feature storage selection, legacy feature index | Superseded | Existing files are left alone |
| Commit Code, Switch and Pull, Create Branch, Merge From | Kept | Feature card actions on the working copy |
| Start a feature conversation, open feature directory | Kept, adapted | Conversation with database context; Open working copy |
| Project Management actions (discovery, design, theme, setup, Create Project, constitution import, Infer Project Details) | Adapted | Projects; the legacy menu is removed and the flows write Project fields through the API |
| Project Management > Remove Working Copy | Adapted | Repository Groups > Repositories > Remove Working Copy (deletes the repository record; the folder is kept) |
| Edit Soul | Kept | DevCraft Settings |
| Create Skill, Standard, Architecture, Project Type | Adapted | Library; saved to the database |
| Git tooling, supported clients, situation setup | Superseded | DevCraft Settings and Agents > Agent Systems |
| `devcraft list [category]` | Adapted | Reads the database library |
| `devcraft merge` | Superseded | Library > Import Existing Library |
| `devcraft select-agent` | Superseded | Agents > Agent Systems |
