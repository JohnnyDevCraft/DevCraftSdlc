# DevCraft

DevCraft is an AI-driven software delivery toolkit. A background service owns the data and runs the agents; the `devcraft` CLI and the desktop app are its clients.

## Install

### macOS and Linux

```sh
DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc" sh -c "$(curl -fsSL https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.sh)"
```

The installer creates `~/.DevCraft`, copies the DevCraft binary and profile seed files into it, preserves an existing `soul.md`, and adds `~/.DevCraft` to the shell path.

By default, the installer chooses the highest published DevCraft SemVer release, including prereleases such as beta builds, that has an archive for your platform; a release published without its archives is skipped. To install a specific release, set `DEVCRAFT_VERSION`. Replace `<version>` with a version from the [Releases page](https://github.com/JohnnyDevCraft/DevCraftSdlc/releases), without the leading `v`:

```sh
DEVCRAFT_VERSION="<version>" DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc" sh -c "$(curl -fsSL https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.sh)"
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

To install a specific release, set `DEVCRAFT_VERSION` before running the installer. Replace `<version>` with a version from the [Releases page](https://github.com/JohnnyDevCraft/DevCraftSdlc/releases), without the leading `v`:

```powershell
$env:DEVCRAFT_VERSION="<version>"; $env:DEVCRAFT_REPOSITORY="JohnnyDevCraft/DevCraftSdlc"; iwr https://raw.githubusercontent.com/JohnnyDevCraft/DevCraftSdlc/master/install.ps1 -UseB | iex
```

Open a new PowerShell window after installation, then run:

```powershell
devcraft
```

## Using the CLI

The CLI requires the DevCraft service. The installers register and start it; `devcraft service status` shows whether it
is running. When the CLI cannot reach the service it opens a recovery menu (status, install or start, retry, settings,
exit) and never falls back to profile files.

Run `devcraft` from any folder. The main menu is the same everywhere:

Board, Work Items, Projects, Repository Groups, Agents, Library, Situational Awareness, DevCraft Settings, Exit.

- **Board**: the Feature cards in column order. Arrow keys move, Space or Enter opens a card's actions (Run, Unblock,
  Complete, Return, Move, Cancel, Release working copy, conversation, git actions), `t` shows closed cards, `/` filters.
- **Work Items**: list, search and filter, create and edit, Import from URL, Mark Ready, project links.
- **Projects** and **Repository Groups**: the records, documents, links, repositories, rescans, resets and update from
  remote, plus the agent-assisted project flows.
- **Agents**: step agents, review agents and Agent Systems (configure the executable, arguments and Active).
- **Library**: skills, standards, architectures, governance and templates; Run skill; create with an agent; import a
  folder or a GitHub library repository.
- **Situational Awareness**: people, log entries and summaries, Summarize, and the situational conversation.
- **DevCraft Settings**: the `AppConfig.json` form, service control and log, rescans, desktop agent instructions,
  imports, Trello watchers and Edit Soul.

The launch folder sets the scope. In a tracked repository (its root or any folder inside it) the header shows
`Scope: <Project>` and the Board, Work Items and Projects open inside that Project. Anywhere else it shows
`Scope: Global`. The CLI creates no `.devcraft` folder and no profile data files.

Interactive conversations use the Agent System's configured interactive arguments, which by default include
permission-bypass flags. The CLI prints the command line before it launches the agent.

### Commands

- `devcraft list` (optionally with a category: `skills`, `standards`, `architectures`, `governance` or `templates`)
  lists the library from the service.
- `devcraft merge` no longer merges a catalog file. It prints "Import library content under Library > Import Existing
  Library" and exits 0.
- `devcraft select-agent` prints "Configure agents under Agents > Agent Systems" and exits 0.
- `devcraft feature list` prints the Board's open cards; `devcraft feature new` points to Work Items > Create Work Item.
- `devcraft -force` repairs an existing repository `.devcraft` folder only.
- `devcraft service ...`, `devcraft mcp` and `devcraft migrate` are described below.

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

`stop`, `install` and `uninstall` also end leftover `devcraft-service` processes that no service manager owns any more, and
print the process ID of each. They act only on their own install folder: `stop` leaves the service of another install
running, and `install` takes over from it.

If another program holds the API port, the service writes one line to its log, exits with code 0 and stays stopped. Free the
port (`devcraft service stop` when it is a leftover), then run `devcraft service start`.

Copy Version 1 data (catalog, projects, working copies, features and their documents, situational awareness, git
branch settings) into the Version 2 database. Version 1 files are backed up and never changed, and the command can be
run again safely:

```sh
devcraft migrate
```

Stop the service before running `devcraft migrate` (`devcraft service stop`, then `devcraft service start` after it
finishes). It is the only command that writes the database directly.

Settings live in `AppConfig.json` beside the binaries (`~/.DevCraft`): data folder, database provider and connection
string, API port (default 5517), agent limit (default 2), agent timeout (default 60 minutes), built-in agent system and
model, branch template and base branch, and the shell used to start agents. Upgrades keep your values and add new
settings with their defaults. `soul.md` beside it is given to every agent run. The API requires the bearer token stored
in `<data folder>/api-token`.

The install scripts above install the CLI and the service together, register the service and start it (set
`DEVCRAFT_NO_SERVICE=1` to skip that). An upgrade stops the service and any
leftover `devcraft-service` process of that install folder before it changes a file, replaces both binaries, starts the
service and waits until the new version answers. If any of this fails, the installer says why, names the log and exits with
an error. Open agents keep their `devcraft-service mcp` processes.

Every tracked agent run opens in a terminal window that DevCraft supervises: it starts the agent with its
instructions, stops it when the run ends, and closes the window. Stopping the service stops the agents it owns first.
See [Agent terminals](docs/terminals.md) for the supported terminals, the Default terminal setting, how runs end and
the smoke runbook.

Automatic merge (off by default) lets DevCraft merge a Feature after every reviewer approved it and the build and tests
passed for that commit. It needs the master switch in Settings and the switch of the Project; see
[Automatic merge](docs/auto-merge.md) for the rules, each status and the limits.

DevCraft Announce (off by default) speaks status changes aloud through the operating system's own speech. Turn it on in
Settings > DevCraft Announce; see [DevCraft Announce](docs/announce.md) for what it says, the per-platform requirements
and the smoke tests.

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
Agent systems, models and thinking levels are found by scanning for `claude` and `codex` (Agents > Agent Systems >
Rescan, or DevCraft Settings > Rescan Agents).

### DevCraft Manager

The service can sync your work to DevCraft Manager and apply directives sent from it. It is off until you connect.
See [MANAGER-SETUP.md](MANAGER-SETUP.md) for setup, what is sent, remote directives, troubleshooting and rollback.

## Release

`Directory.Build.props` holds the one product version. The CLI, the service and the core library get it as their
assembly version; the desktop app generates its version module and packaging metadata from it on every build, and the
release workflow derives the tag from it. No other file holds a copy, and no test pins the current value.

A merge to `master` publishes that version. The Release workflow tests the commit, publishes self-contained binaries for
macOS, Linux and Windows (each packaged with the `profile` seed folder and the installer script), builds the desktop
installers, and attaches everything to a GitHub Release. The workflow creates the `v<version>` tag on the merged commit.
If that version's tag already exists, the merge publishes nothing.

A pushed `v*.*.*` tag also runs the workflow, and it must match the `<Version>` in `Directory.Build.props` or the run
fails. Do not create the tag or the GitHub Release by hand before the merge: the workflow then sees the tag and skips
publishing, which leaves a release with no assets.

### Bumping the version

1. Edit `<Version>` in `Directory.Build.props` (`X.Y.Z` or `X.Y.Z-prerelease`). Nothing else holds the product version: the desktop app's version module, its packaging metadata, the installer names and the release tag are all derived from it at build time.
2. Add the release notes as `docs/release-notes/<version>.md`.
3. Commit, open a pull request and merge it to `master`.
