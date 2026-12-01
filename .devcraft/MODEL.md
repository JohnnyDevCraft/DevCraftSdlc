# Data Model

## Purpose

Track the current model structure for DevCraft.

## DDL

```sql
-- No relational database schema. Persistence is JSON and Markdown files,
-- plus optional MongoDB collections for situational awareness.
```

## Entities Found in Code

All entities are immutable C# records in `src/DevCraft.Cli/`.

### ProjectDevCraftConfiguration (repository `.devcraft/configure.json`)

- `ProjectKey` (GUID string), `SelectedFeatureStorage` (nullable), `FeaturesIndexPath` (default `features.json`), `ProjectProfile`, `Features` (list of `DevCraftFeature`)

### ProjectProfile

- `Name`, `Purpose`, `Description`

### DevCraftFeature

- `Name`, `Slug`, `ShortDescription`, `FolderName` (GUID), `StorageType`, `ExternalReference` (nullable), `Status` (default `Discovery`)
- Statuses: Discovery, Clarification, Research, Planning, Analysis, Implementation, Complete

### SystemCentralProject (profile `features/projects.json`)

- `ProjectKey`, `Name`, `Slug`, `RepositoryPath`, `Features`; derived `RepositoryName`
- JSON keys: project `id`, `name`, `slug`, `repo-location`, `repo-name`, `features`; feature `id`, `feature-name`, `slug`, `description`, `folder-name`, `storage-type`, `work-item-id`, `external-reference`, `status`
- `SystemCentralProjectsIndex` wraps the `Projects` list

### DevCraftProfileConfiguration (profile `configure.json`)

- Catalog lists of `ProfileCatalogDocument`: `Skills`, `Standards`, `Architectures`, `Templates`, `ProjectTypes`, `FeatureStorageTypes`
- `SupportedClients` (list of `SupportedTerminalClient`)
- `SituationEnabled` (default false), `SituationScale` (`weeks` or `sprint`), `SituationStorage` (`file` or `database`), `SituationConnection` (nullable MongoDB connection string), `SchemaVersion` (currently 1), `DefaultFeatureStorage` (default `system-central`)

### ProfileCatalogDocument

- `Slug`, `Name`, `Description`, `Path` (relative to the profile folder)

### SupportedTerminalClient and TerminalClientOperation

- `Slug`, `Name`, `Description`, `Scan` operation, `Session` operation; each operation has a description, command, and argument template with `{workingDirectory}` and `{prompt}` placeholders
- Built-in slugs: `codex`, `claude-code`, `github-copilot`

### TerminalAgent

- `Kind` (`Codex`, `Claude`, `GitHubCopilot`), `DisplayName`, `Command`, `IsInstalled`

### SoulSetupAnswers (profile `soul.md`)

- `OperatorName`, `WorkAndAssistanceContext`, `AssistantName`, `ResponseStyle`, `DefaultTerminalAgent`

### Situational Awareness

- `SituationPerson`: `RowId`, `FirstName`, `LastName`, `Email`, `Phone`, `Relation`, `Status`, `JobTitle`, `AssignedTeam`, `Organization`, `InactiveDate` (nullable)
- `SituationLogEntry`: `RowId`, `DateTime`, `LogData`, `IsCompressed`
- `SituationSummary`: `RowId`, `DateTime`, `SummaryData`, `Type` (`week`, `sprint`, `month`, `quarter`, `year`), `IsCompressed`
- `SituationSnapshot`: `People`, `LogEntries`, `Summaries`

### Scan and Detection

- `ProjectScanResult`: `ProjectProfile`, `Projects` (list of `DetectedProject` with `Name`, `Type`), `AiDrivenSdlc` (detected flag and name)
- `MarkerDefinition`: name, `MarkerCategory` (`SdlcWorkflow` or `AgentConfiguration`), and marker paths
- `ProfileState`: `ProfileDirectory`, `SoulFilePath`, `ProfileDirectoryExists`, `SoulFileExists`
- `FolderReadiness`: `ReadyForDevCraft` or `HasCode`

## Relationships

- A repository configuration has one `ProjectProfile` and many `DevCraftFeature` entries.
- The profile projects index has many `SystemCentralProject` entries, each linked to a repository by `ProjectKey` and holding many `DevCraftFeature` entries.
- A feature's `FolderName` points to its artifact folder: `<profile>/features/<guid>` for system-central storage or `<repo>/.devcraft/features/<guid>` for repo-central storage.
- Summaries compress lower-level records: week from log entries; sprint from log entries and week summaries; month from week summaries; quarter from month summaries (or sprint summaries when the scale is `sprint`); year from quarter summaries. Compressed sources are flagged `IsCompressed`.

## Persistence

- Repository: `.devcraft/configure.json`, `.devcraft/version`, Markdown control files, and `.devcraft/features/<guid>/` for repo-central features; the SpecKit constitution MD5 is recorded in `.devcraft/README.md`
- Profile: `configure.json`, `soul.md`, `initialized.md`, `DevCraft.md`, `features/projects.json`, `features/<guid>/`
- Situational file storage: `<profile>/situation/people.json`, `log-entries.json`, `summaries.json`
- Situational database storage: MongoDB collections `People`, `LogEntries`, and `Summaries` in the connection string's database, or `DevCraft` when none is named
- Work-item storage modes (GitHub issue, Azure DevOps, JIRA) keep only `.devcraft/configure.json` and `.devcraft/features.json` in the repository; artifacts live on the work item

## Constraints

- Feature folders use GUID names in both repo-central and system-central storage.
- Feature status defaults to `Discovery` when missing.
- Feature storage values: `system-central` (default) and `repo-central` are local modes; work-item modes are external.
- `SituationScale` normalizes to `weeks` unless `sprint`; `SituationStorage` normalizes to `file` unless `database`.
- Database situation storage requires a MongoDB connection string.
- Catalog merges replace entries with the same slug and append new slugs.
- Repository `.devcraft/configure.json` and profile `features/projects.json` feature lists must stay aligned; the central index is authoritative for status.

## Notes

- File-backed Markdown artifacts under `.devcraft/` remain the primary workflow model.
- The model will be refined when project discovery moves to Model Design.
