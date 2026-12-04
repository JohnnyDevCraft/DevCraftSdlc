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
| `devcraft feature new` | Superseded | Prints "Create work items from Work Items > Create Work Item (or the UI)" and exits 0 |
| Feature storage selection, legacy feature index | Superseded | Existing files are left alone |
| Commit Code, Switch and Pull, Create Branch, Merge From | Kept | Feature card actions on the working copy |
| Start a feature conversation, open feature directory | Kept, adapted | Conversation with database context; Open working copy |
| Project Management actions | Adapted | Projects |
| Edit Soul | Kept | DevCraft Settings |
| Create Skill, Standard, Architecture, Project Type | Adapted | Library; saved to the database |
| Git tooling, supported clients, situation setup | Superseded | DevCraft Settings and Agents > Agent Systems |
| `devcraft list [category]` | Adapted | Reads `GET /api/library/{kind}`: skills, standards, architectures, governance, templates (titled Project Types); feature-storage and clients now get the unknown-category error |
| `devcraft merge` | Superseded | Library > Import Existing Library |
| `devcraft select-agent` | Superseded | Agents > Agent Systems |
