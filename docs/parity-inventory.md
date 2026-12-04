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

## Repository Groups

| UI route or control | API call | CLI equivalent | Test | Status |
|---|---|---|---|---|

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
| `devcraft feature new` | Superseded | Work Items > Create Work Item |
| Feature storage selection, legacy feature index | Superseded | Existing files are left alone |
| Commit Code, Switch and Pull, Create Branch, Merge From | Kept | Feature card actions on the working copy |
| Start a feature conversation, open feature directory | Kept, adapted | Conversation with database context; Open working copy |
| Project Management actions | Adapted | Projects |
| Edit Soul | Kept | DevCraft Settings |
| Create Skill, Standard, Architecture, Project Type | Adapted | Library; saved to the database |
| Git tooling, supported clients, situation setup | Superseded | DevCraft Settings and Agents > Agent Systems |
| Configure DevCraft menu | Removed | DevCraft Settings (Package 8); the profile `configure.json` stays on disk untouched |
| Add DevCraft To Desktop Agent | Adapted | DevCraft Settings > Desktop Agent Instructions, built by the service |
| Configure DevCraft > Import Settings (agent launch) | Superseded | DevCraft Settings > Import Existing Library |
| `devcraft list [category]` | Adapted | Reads the database library |
| `devcraft merge` | Superseded | Library > Import Existing Library |
| `devcraft select-agent` | Superseded | Agents > Agent Systems |
