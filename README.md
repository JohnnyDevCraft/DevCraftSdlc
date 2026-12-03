# DevCraft

DevCraft is an AI-driven software delivery toolkit with a console-first workflow, profile-level skills, standards, architectures, project types, and feature storage modes.

## Install

### macOS and Linux

```sh
DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc" sh -c "$(curl -fsSL https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.sh)"
```

The installer creates `~/.DevCraft`, copies the DevCraft binary and profile seed files into it, preserves an existing `soul.md`, and adds `~/.DevCraft` to the shell path.

By default, the installer chooses the highest published DevCraft SemVer release, including prereleases such as beta builds. To install a specific release, set `DEVCRAFT_VERSION`, for example:

```sh
DEVCRAFT_VERSION="2.0.0-beta.10" DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc" sh -c "$(curl -fsSL https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.sh)"
```

After installation, refresh your shell:

```sh
. ~/.zshrc
```

If you use Bash, refresh the Bash profile file that the installer reports.

### Windows PowerShell

```powershell
$env:DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc"; iwr https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.ps1 -UseB | iex
```

The installer creates the profile DevCraft folder under your user profile, copies `devcraft.exe` and the profile seed files into it, preserves an existing `soul.md`, and adds that folder to the user PATH.

Run the same command again to upgrade. It replaces `devcraft.exe`, even while DevCraft is open in another window, and refreshes the DevCraft profile files, while keeping `soul.md`, `configure.json`, and `features/projects.json`.

The command works in both Windows PowerShell 5.1 and PowerShell 7. Set `DEVCRAFT_NO_MODIFY_PATH` to any value before running the installer to leave the user PATH unchanged.

To install a specific release, set `DEVCRAFT_VERSION` before running the installer:

```powershell
$env:DEVCRAFT_VERSION="2.0.0-beta.10"; $env:DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc"; iwr https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.ps1 -UseB | iex
```

Open a new PowerShell window after installation, then run:

```powershell
devcraft
```

## Commands

List the installed profile catalog:

```sh
devcraft list
```

Merge another DevCraft catalog into the profile catalog:

```sh
devcraft merge ./configure.json
```

The merge command reads `Skills`, `Standards`, `Architectures`, and `ProjectTypes` from the supplied JSON file and merges them into `~/.DevCraft/configure.json`. Existing entries with the same slug are replaced, and new slugs are appended.

## Version 2: service, automation and desktop app

Version 2 adds a background service (`devcraft-service`) that owns a relational database (SQLite by default; SQL
Server or MySQL by setting), the Local DevCraft API on `127.0.0.1`, and a one-minute automation loop that runs agents
for Work Items and their Features. The desktop app in `src/DevCraft.UI` and the CLI are clients of the service.

Run the service as a per-user service (launchd on macOS, a systemd user unit on Linux, the sign-in Run key on
Windows; no administrator rights):

```sh
devcraft service install     # also starts it
devcraft service status      # not installed | stopped | running   (add --json for scripts)
devcraft service stop
devcraft service start
devcraft service uninstall
```

Copy Version 1 data (catalog, projects, working copies, features and their documents, situational awareness, git
branch settings) into the Version 2 database. Version 1 files are backed up and never changed, and the command can be
run again safely:

```sh
devcraft migrate
```

Settings live in `AppConfig.json` beside the binaries (`~/.DevCraft`): data folder, database provider and connection
string, API port (default 5517), agent limit (default 2), agent timeout (default 60 minutes), built-in agent system and
model, branch template and base branch, and the shell used to start agents. Upgrades keep your values and add new
settings with their defaults. `soul.md` beside it is given to every agent run. The API requires the bearer token stored
in `<data folder>/api-token`.

The install scripts above install the CLI and the service together, register the service and start it (set
`DEVCRAFT_NO_SERVICE=1` to skip that). An upgrade stops the service, replaces both binaries and starts it again.

### Work Items, Projects and Repo Groups

Each Work Item has a Project list, shown in the left column of the Work Item and editable on the New and Edit form.
Each Project is **Writes** (the work changes it and gets one Feature) or **Reference Only** (agents read and review it;
no Feature). A Work Item can be marked Ready only when the list has at least one Project.

- After Mark Ready, the WorkItem Init agent may add Projects and switch Writes links to Reference Only; it never removes
  a link or makes one Writes. Its changes show "added by agent" or "changed by agent", and you can change them back.
- DevCraft then needs a Repo Group where every Project in the list has a free copy on the base branch with a clean
  tree. While it waits, the Work Item lists each blocked repository and why (held by another Work Item, uncommitted
  changes, wrong branch, no copy in the group). Changing the list while it waits, or Rerun Init, runs the agent again.
  The list is locked while WorkItem Init is running.
- Once Features exist, adding a Writes Project creates a Feature for it; removing or downgrading one cancels its open
  Feature after you confirm.
- A badge beside the status shows when an agent is working on the Work Item or its Features.
- Only Features about to run (Run pressed, or Full or Gated automation) get working copies. Release working copy frees
  a Feature's copy when no work can be stranded; Make safe and release commits, pushes the Feature branch and switches
  the copy to the base branch first.
- Trello cards pick their Projects by label: each label named after a Project links it (ignoring case). A card with no
  such label stays in the intake list and gets one comment from DevCraft.

### Desktop app

The desktop app is installed separately and needs the service running; when it cannot reach the service it shows a
banner with Install and Start buttons. Each GitHub Release has one installer per platform:

| Platform | File |
|---|---|
| Windows x64 | `DevCraft-Setup-<version>-win-x64.exe` (per-user, no administrator rights) |
| Windows Arm64 | `DevCraft-Setup-<version>-win-arm64.exe` |
| Ubuntu/Debian x64 | `DevCraft-<version>-linux-amd64.deb` (`sudo apt install ./DevCraft-<version>-linux-amd64.deb`) |
| Ubuntu/Debian Arm64 | `DevCraft-<version>-linux-arm64.deb` |
| macOS Apple silicon | `DevCraft-<version>-mac-arm64.dmg` |

The installers are not code-signed yet. Windows SmartScreen asks you to confirm ("More info", "Run anyway"). On macOS,
open the app the first time with right-click, Open (or `xattr -dr com.apple.quarantine /Applications/DevCraft.app`).

Agents run unattended with full access in your own login shell (so they have your `PATH`, `gh`, and tracker tools).
Agent systems, models and thinking levels are found by scanning for `claude` and `codex` (Agents screen, Reinitialize
agents).

## Release

DevCraft releases are published from Git tags.

1. Push the repository to GitHub.
2. Commit and push these changes.
3. Create and push a version tag:

```sh
git tag v0.1.0
git push origin v0.1.0
```

GitHub Actions will test the project, publish self-contained binaries for macOS, Linux, and Windows, package each binary with the `profile` seed folder and installer script, and attach the packages to the GitHub Release.
