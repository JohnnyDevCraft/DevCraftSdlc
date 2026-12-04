# Architecture

## Purpose

Track the chosen architecture and important design decisions for DevCraft.

## Selected Architecture

- Primary Architecture: Undecided during project discovery (implemented code is a single-project, flat-namespace .NET console application)
- Supporting Architecture: .NET console tooling

## Languages and Frameworks

- Language: C# with nullable reference types and implicit usings enabled
- Runtime: .NET 10 (`net10.0`), published as self-contained single-file binaries for `osx-arm64`, `osx-x64`, `linux-x64`, and `win-x64`
- Console UI: Spectre.Console 0.57.2 for menus, prompts, markup, and status output
- Form and text editing: Terminal.Gui 2.5.0 and Terminal.Gui.Editor 2.5.7 for pre-filled field forms and long-text editors
- ASCII art: Figgle 0.6.6 and Figgle.Fonts 0.6.6 (Standard font) for the logo
- Optional database: MongoDB.Driver 3.12.0 for situational awareness storage
- Tests: xUnit 2.9.3, Microsoft.NET.Test.Sdk, coverlet.collector
- Installers: POSIX shell (`install.sh`) and PowerShell (`install.ps1`, Windows PowerShell 5.1 and PowerShell 7)
- Current version: `1.0.0-beta.19` (set in `src/DevCraft.Cli/DevCraft.Cli.csproj`)

## Project Structure

- `DevCraft.slnx` - solution file
- `src/DevCraft.Cli/` - the `devcraft` console application (namespace `DevCraft.Cli`, one type per file)
- `tests/DevCraft.Cli.Tests/` - xUnit tests with hand-written fakes for console interaction, AI launchers, scanners, and directory openers
- `tests/*.ps1`, `tests/*.sh` - installer release-selection and end-to-end tests
- `profile/` - profile seed content copied into `~/.DevCraft`: `DevCraft.md` rules, `initialized.md`, `configure.json` catalog, `skills/`, `templates/`, `feature-storage/`, `features/projects.json`, `project-types/`
- `install.sh`, `install.ps1` - release download and profile installers
- `.github/workflows/ci.yml`, `.github/workflows/release.yml` - CI and tag-driven release

## Modules or Layers

- Module 1: Workflow rules and templates
- Module 2: DevCraft project and feature artifact management
- Module 3: Console presentation and commands
- Module 4: Installation scripts and profile-folder runtime layout
- Module 5: Plugin and extension loading from the installed profile folder
- Module 6: First-run soul file setup and identity context
- Module 7: Agent-style terminal UI shell
- Module 8: External AI client adapters
- Module 9: Situational awareness logs, people, and summary compression
- Module 10: Repository DevCraft installation, version tracking, and upgrade
- Module 11: Feature storage modes and the system-central projects index
- Module 12: Repository document agents (Import SpecKit Constitution, Infer Project Details)

## Implemented Component Map

- Entry and routing: `Program.cs` calls `DevCraftCli.Run`, which routes `list [category]`, `feature ...`, `merge <file>`, `select-agent`, and `-force`, then runs `StartupFlow` and the interactive `DevCraftMenuCommand`
- Startup: `StartupContextResolver`, `ProfileStateDetector`, `ProfileStructureInitializer`, soul setup (`SoulFileWriter`, `SoulAnswersStore`, `SoulDefaultAgentStore`), `FolderReadinessDetector`, `MarkerScanner` and `MarkerCatalog`, AI project scan (`TerminalAiProjectScanner`, `ProjectScanPromptBuilder`, `ProjectScanJsonParser`)
- Repository installation: `DevCraftInstaller` writes `.devcraft/` control files from profile templates only when they are missing; `DevCraftRepositoryVersionStore` and `DevCraftVersionComparer` drive the AI-run repository upgrade (`TerminalDevCraftRepositoryUpgradeLauncher`)
- Catalog: `ProfileConfigurationReader` and `DevCraftProfileConfigurationWriter`, `ProfileDocumentCatalogBuilder`, `CatalogMergeCommand`, `ListCommand`
- Features: `FeatureCommand`, `FeatureStorageResolver` and `FeatureStorageSelector`, `ProjectDevCraftConfigurationStore`, `SystemCentralProjectsStore` and `SystemCentralProjectsSynchronizer`, `CodeFeatureDirectoryOpener`
- AI client adapters: `SupportedTerminalClientCatalog` (Codex, Claude Code, GitHub Copilot via `gh copilot`), `TerminalAgentCatalog`, `CommandLocator`, `TerminalClientOutputExtractor`, `JsonPayloadExtractor`
- Agent handoff: `AgentHandoff`, `AgentHandoffPrompter`, `AgentHandoffPromptBuilder`, `FeatureAiSessionLauncher`
- Situational awareness: `ISituationStore` with `FileSituationStore` and `MongoSituationStore`, `SituationStoreFactory`, `SituationCompressionService`, `SituationMigrationService`, `SituationPromptContextBuilder`, `TerminalSituationSummaryGenerator`
- Project flows (Beta 12): `Cli/Projects` (`ProjectAgentFlows`, `InteractiveProjectSession`, `ProjectHandback`, `ProjectDocumentMapping`, `CreateProjectFlow`); `TerminalRepositoryDocumentAgent` remains for commit messages and the repository upgrade; `SpecKitConstitutionRecord` locates the constitution and computes its MD5
- Desktop agents: `DesktopAgentInstructionsBuilder` builds instructions for desktop AI agents
- Presentation: `CliLogoRenderer`, `ConsoleLogoWriter`, `CliHeaderContextProvider`, `TerminalGuiHeader`, `TerminalGuiFieldEditor`, `TerminalGuiTextEditor`, `SpectreConsoleInteraction`

## Integration Notes

- External systems: User profile filesystem; installed terminal AI CLIs (`codex`, `claude`, `gh copilot`); optional MongoDB; GitHub Releases for installer downloads; Visual Studio Code (`code`) for opening feature directories
- Async processing: None; the CLI runs synchronously and starts external AI client processes
- Data boundaries: File-backed `.devcraft/` artifacts inside projects and a profile-level `.DevCraft` installation folder (override with `DEVCRAFT_HOME`) that holds runtime files, Markdown structure files, the soul file, catalog configuration, the central features index, and situational awareness data

## Key Design Decisions Found in Code

- Seams for testability: console interaction, AI scanners, session launchers, upgrade launchers, document agents, and situation stores sit behind interfaces (`IConsoleInteraction`, `IAiProjectScanner`, `IFeatureAiSessionLauncher`, `IDevCraftAiSessionLauncher`, `IDevCraftRepositoryUpgradeLauncher`, `IRepositoryDocumentAgent`, `ISituationStore`, `ISituationSummaryGenerator`, `IFeatureDirectoryOpener`) with fakes in tests.
- Headless AI work (folder scan, repository upgrade, summary compression, Infer Project Details, SpecKit import) runs the default agent non-interactively and parses a JSON payload from its output; interactive work hands the terminal to the selected client.
- Edits and defaults use pre-filled Terminal.Gui forms and text editors.
- Repository `.devcraft/configure.json` is the source for the active codebase; the profile `features/projects.json` is the cross-repository index. Both are kept in sync, and the central index wins for feature status.
- Feature folders use GUID names under `.devcraft/features/<guid>` (repo-central) or `~/.DevCraft/features/<guid>` (system-central).
- The profile configuration carries a `SchemaVersion` (currently 1).

## Notes

Architecture is still in the Brainstorming discovery stage. The implementation is a .NET console application using Spectre.Console, with Figgle ASCII art for terminal branding.

Terminal UI direction: DevCraft should move toward an agent-style console interface with a persistent top identity/header area, a scrolling middle activity/transcript area, and a bottom input area for operator messages and answers. The operator specifically wants a Copilot/Codex-like terminal experience where DevCraft prompts with a question, the operator answers below, and DevCraft operates based on those answers.

External AI client direction: DevCraft may integrate with installed AI clients through adapter-style wrappers. Candidate clients are Codex CLI, Claude Code, and GitHub Copilot CLI. Initial integration should prefer scriptable/non-interactive modes when available, keep permissions explicit, and surface command activity in the DevCraft terminal transcript.

External client launch direction: DevCraft should support direct handoff by launching the selected AI CLI client in the current terminal window. In that mode, DevCraft prepares the required initial prompt or context, starts the external client process, and lets that client own the interactive terminal UI. DevCraft does not need to manage passthrough, follow-up messages, or the external client's conversation transcript beyond the initial prompt.

AI client selection direction: The external AI client is selected per interaction. When DevCraft is about to launch a client for the rest of an interaction, it asks the operator which available client to use, such as Codex, GitHub Copilot, or Claude AI. This is not stored as a permanent soul-file default. Before client selection on every handoff, DevCraft asks for an optional starting prompt in a long-text window and appends it as the final section of the generated prompt.

Installation direction: DevCraft lives in this repository during development and is installed through repo-local scripts. Linux and macOS use a shell script; Windows uses a PowerShell script. The install process downloads a GitHub release package and copies the binary plus Markdown structure files into a `.DevCraft` folder in the user's profile.

Extension direction: The installed profile `.DevCraft` folder will also be the load location for future DevCraft plugins and related add-ons. Exact plugin structure, discovery rules, trust model, and loading mechanism are not yet designed. Catalog extension is currently done by `devcraft merge`, which merges Skills, Standards, Architectures, and ProjectTypes by slug into the profile `configure.json`.

Soul direction: On launch, DevCraft first checks whether the installed profile `.DevCraft` folder exists, then checks for a soul file inside that folder. If the soul file does not exist, DevCraft prompts the operator to describe who they want their AI to be and who they are, so the AI can use that context when assisting. The first-run prompts are: `What should I call you?`, `Tell me what you do and how I'll be able to assist you.`, `What would you like me to be called?`, and `How would you like me to respond to you?` The soul file is `soul.md`, with Operator, AI Identity, and DevCraft Defaults sections.

Default terminal AI agent direction: Soul setup also detects installed terminal AI agents and asks which one should be the default for console-launched AI work. Detection covers Codex, Claude AI, and GitHub Copilot. The selected default is recorded in `soul.md` and used for automated project-learning prompts unless a later flow asks the operator to override it.
