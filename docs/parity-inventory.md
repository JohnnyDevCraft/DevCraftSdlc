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
| Project Management actions | Adapted | Projects |
| Edit Soul | Kept | DevCraft Settings |
| Create Skill, Standard, Architecture, Project Type | Adapted | Library > Create ...; the conversation writes a temporary file that is saved through `POST /api/library/{kind}` |
| Git tooling, supported clients, situation setup | Superseded | DevCraft Settings and Agents > Agent Systems |
| `devcraft list [category]` | Adapted | Reads the database library |
| `devcraft merge` | Superseded | Prints "Import library content under Library > Import Existing Library" and exits 0 |
| `devcraft select-agent` | Superseded | Prints "Configure agents under Agents > Agent Systems" and exits 0 |
| Supported terminal clients (`SupportedClients`, incl. GitHub Copilot) | Superseded | Agents > Agent Systems. Copilot users lose the legacy client: the agent system scanner knows Claude Code and Codex only, and there is no route to create a system |
