# Agent terminals

From 2.0.0-beta.13 every tracked agent run opens in a terminal window. This covers Feature steps, Blocked runs,
WorkItem Init, tracker imports, PR reviews and summaries, at every automation level. The automation level still decides
*when* a run starts. It no longer decides *how* the run starts. There is no headless path left.

DevCraft supervises each window. A small supervisor script starts in the terminal, writes its process id, waits for
DevCraft's go-ahead, then runs the agent in the foreground. You can read along and type into the agent. DevCraft starts
the agent with its instructions automatically.

Items marked *[unverified]* have not yet been checked on that platform. The smoke runbook at the end shows how to check them.

## Supported terminals

The **Window close** column says what happens to the window when a run ends:

- `OnExit`: the window closes by itself when the supervisor script exits.
- `ByHandle`: DevCraft closes the window by its handle.
- `Limited`: DevCraft tries to close the window but cannot guarantee it. The agent is always stopped either way.

### Linux

| Terminal | Id | Window close |
|---|---|---|
| System default (x-terminal-emulator) | `x-terminal-emulator` | `OnExit` |
| GNOME Terminal | `gnome-terminal` | `OnExit` |
| Ptyxis | `ptyxis` | `OnExit` |
| Konsole | `konsole` | `OnExit` |
| Xfce Terminal | `xfce4-terminal` | `OnExit` |
| Tilix | `tilix` | `OnExit` |
| kitty | `kitty` | `OnExit` |
| Alacritty | `alacritty` | `OnExit` |
| WezTerm | `wezterm` | `OnExit` |
| Ghostty | `ghostty` | `OnExit` |
| xterm | `xterm` | `OnExit` |

Some terminal profiles keep a window open after its program exits (for example GNOME Terminal's "When command exits:
Hold the terminal open"). With that setting the window stays open after the agent has stopped. Close it yourself, or
change the profile.

### macOS

| Terminal | Id | Window close |
|---|---|---|
| Terminal | `terminal` | `Limited` |
| iTerm2 | `iterm2` | `Limited` |
| Ghostty | `ghostty` | `OnExit` |
| kitty | `kitty` | `OnExit` |
| Alacritty | `alacritty` | `OnExit` |
| WezTerm | `wezterm` | `OnExit` |

Terminal and iTerm2 keep their window after the script exits. DevCraft closes the window through AppleScript, using the
window's tty. macOS asks once whether the DevCraft service may control Terminal or iTerm2 (System Settings > Privacy &
Security > Automation). Until you allow it, the windows stay open. *[unverified]*: the AppleScript close is marked
`Limited` until a macOS smoke run confirms it works.

DevCraft closes a window by tty only while it knows the run still holds that tty: it must have seen the run's script
alive during this stop. macOS gives a freed tty to the next window you open, so after a restart a run whose script is
already gone has its window left alone rather than risk closing one of your own windows. Close such a window yourself.

### Windows

| Terminal | Id | Window close |
|---|---|---|
| Windows Terminal | `windows-terminal` | `OnExit` |
| PowerShell 7 | `pwsh` | `OnExit` |
| Windows PowerShell | `powershell` | `OnExit` |
| Command Prompt | `cmd` | `OnExit` |

On Windows the run's processes are grouped in a Job Object (`DevCraft-<runId>`). DevCraft stops the agent by ending that
job. *[unverified]*: the Windows supervisor script, the Job Object stop and the window close have not yet been run on
Windows. When a step finishes, the supervisor script first runs `taskkill /T` without `/F`, then `/F` after 5 seconds.
An agent running in the shared console owns no window, so the first `taskkill` probably does nothing and every Windows
stop is in practice the forced one after 5 seconds.

## Choosing a terminal

- **UI:** Settings > Shell & situation > Default terminal. The list shows the terminals detected on this computer, with
  "(window may stay open)" next to `Limited` ones. The note under the list says what happens to the chosen terminal's
  window. Use **Rescan terminals** after installing a new terminal.
- **CLI:** `devcraft` > DevCraft Settings > Edit settings (Default terminal), and DevCraft Settings > Rescan Terminals.
- **Validation:** a new choice is saved only if that terminal is detected on this computer. Otherwise the save is refused
  (`400`), the message lists the detected terminal ids, and no setting is saved. An empty choice always saves and means
  the platform default. A choice that is already stored is not checked again. If you later uninstall that terminal, other
  settings still save, and the UI shows it as "(not found)".
- If the chosen terminal is missing when a run starts, the run opens in the platform default instead. DevCraft writes a
  note on the Feature ("The preferred terminal 'x' is not available on this machine…").

## Open in Terminal and Open in VS Code

From 2.0.0-rc.1 you can open a Feature's working copy in a new terminal window or in VS Code: in the UI from the
Feature details (the two buttons beside the Repo Group) and the Work Item's Feature row menu; in the CLI from the Board
card menu, the Work Item's "Feature actions…" and each copy in the Repo Group details. The service starts the program on the
machine it runs on (`POST /api/launch`), detached, with an argument list and no shell. A launch never blocks the UI or
the CLI, and a failure is reported in the client.

- **Terminal:** the Default terminal setting (else the platform default), opened at the folder:

  | Platform | Terminal | Folder form |
  |---|---|---|
  | macOS | Terminal, iTerm2, Ghostty | `open -a <App> <folder>` *[unverified]* |
  | macOS | kitty, Alacritty, WezTerm | `open -na <App> --args --directory / --working-directory / start --cwd <folder>` *[unverified]* |
  | Linux | GNOME Terminal, Xfce Terminal, Tilix, Ghostty | `--working-directory=<folder>` |
  | Linux | Ptyxis, Alacritty | `--working-directory <folder>` |
  | Linux | Konsole | `--workdir <folder>` |
  | Linux | kitty | `--directory <folder>` |
  | Linux | WezTerm | `start --cwd <folder>` |
  | Linux | xterm | started in the folder |
  | Windows | Windows Terminal | `wt.exe -d .` in the folder *[unverified]* |
  | Windows | PowerShell 7, Windows PowerShell, Command Prompt | a new console in the folder *[unverified]* |

  A terminal without a confirmed folder form is shown with "Open in Terminal" disabled and the reason (Settings and the
  CLI's terminal list say so too).
- **VS Code:** the install chosen in Settings > Open in VS Code (CLI: Edit settings, "Open in VS Code"), else the first
  install found. DevCraft looks for the `code` command on `PATH`, the macOS `Visual Studio Code.app` bundles and the
  Windows `Code.exe` installs (Windows and the macOS bundle search are *[unverified]*). On macOS a bundle opens with
  `open -a <bundle> <folder>`; elsewhere the resolved program runs with the folder as its argument (on Windows `Code.exe`,
  never `code.cmd`). A stored choice that is no longer installed is refused with the reason; **Rescan** in Settings (CLI:
  Rescan Terminals and VS Code) reads both lists again.
- `DEVCRAFT_DISABLE_CLIENT_LAUNCH=1` in the service's environment turns every launch into a refusal (used by tests and
  headless hosts).
- The launch endpoint is "ask first" for agents: DevCraft cannot tell an agent's call from yours.

## The desktop session

A terminal window can only open where a desktop is available to the DevCraft service.

- **Linux:** the systemd user service needs `DISPLAY` or `WAYLAND_DISPLAY`, plus `XDG_RUNTIME_DIR` and
  `DBUS_SESSION_BUS_ADDRESS`. DevCraft reads them from the user's systemd environment. If a run fails with "no graphical
  session", log in to the desktop and run `systemctl --user import-environment DISPLAY WAYLAND_DISPLAY XDG_RUNTIME_DIR DBUS_SESSION_BUS_ADDRESS`.
  Then run the step again.
- **macOS:** the service must run as the LaunchAgent that `devcraft service install` sets up, in your logged-in session.
  The terminal app must be allowed to open. *[unverified]*
- **Windows:** the service runs at sign-in from the per-user Run key, so it shares your desktop. *[unverified]*

If no terminal can be opened, the run fails at once and the Feature is Blocked with the reason. DevCraft never retries
headless. The Blocked agent's run fails the same way and is not relaunched in a loop.

## How runs end

| What happens | Run outcome | Window |
|---|---|---|
| The agent reports through the API (`complete`, `block`, `complete-implementation`, …) | the reported outcome | After a short settle (3 s), DevCraft asks the agent to stop. If it has not stopped after the stop grace (`Automation.StopGraceSeconds`, default 10 s), DevCraft forces it. Then the window closes. The next stage starts only after the old session is gone. |
| You cancel the run | `Canceled` | Stopped the same way, and the window closes. |
| A managed Feature run (step, Blocked or review), attended or not, or any unattended run, reaches the timeout (`Automation.AgentTimeoutMinutes`, default 60) | `TimedOut`; a step blocks its Feature, a Blocked run or review leaves a comment | Stopped and closed. |
| A Claude Code Feature run sits at its prompt for 5 minutes without reporting (see below) | `Failed` (end reason `InputWait`); a step blocks its Feature, a Blocked run escalates, a review leaves a comment | Stopped and closed. Uncommitted changes in the working copy are kept. |
| The agent exits, or you close the window, before it reports | `Failed`, and the Feature is Blocked | Any leftover agent processes are stopped. The supervisor stays at a review prompt for up to 10 minutes so you can read the output. Press Enter to close it. A run is completed only by an accepted report, never by an exit. |
| The DevCraft service stops (`devcraft service stop`, systemd, logout, `POST /api/service/stop`) | `Released` (or the reported outcome, if the agent reported first) | Every session DevCraft owns is stopped and its window closed, within about 45 s. No new runs start while the service is stopping. Released runs start again under the stage rules when the service is back. |
| The service crashes or is killed, then starts again | `Released`, or the reported outcome | At startup, DevCraft finds the leftover sessions by their recorded identity and stops them. |

**Attended and unattended.** A run is *attended* when it started at automation level None, from an operator's Run on a
Gated stage, or from "Run Init interactively". Every other run is *unattended*. The timeout bounds every managed Feature
run (a step, a Blocked run or a review), attended or not, and every unattended run. Only an attended run without a
Feature (WorkItem Init for a tracker sign-in) has no timeout. A run is stopped at the timeout even if you are typing
into it. Typing never extends the timeout and never changes the run's state. Only the agent's report does.

## Questions, blocks and automatic resolution

Nobody has to watch a managed Feature run. Its prompt and its opening message tell the agent never to wait for an answer
in the terminal: it saves its work, reports a block through the API with its questions, and ends. You can still type
into the window; that is optional and never required.

- **The Blocked agent resolves blocks.** After a step blocks, the Blocked agent reviews the requirements, Project
  documents, code, tests, decisions and Feature log. If it can answer within its authority, it unblocks with each answer
  and its evidence, and the step resumes with a prompt that names the block and its answer. If it cannot (scope,
  credentials, access, security policy, an irreversible action), it leaves one actionable comment and ends; the Feature
  stays blocked for you.
- **Attempt limit.** `Automation.MaxBlockResolutionAttempts` (default 2, minimum 0, restart needed) is how many
  Blocked runs automation may start for a Feature before it stops. Each Blocked run counts, including one that timed out,
  failed or could not start, and blocks DevCraft writes itself (a timeout, an exit without a report) count like any
  other. At the limit, one entry is written: "Automatic resolution stopped after n attempts. Answer in the Feature log,
  then Unblock, or press Run to allow another attempt." With 0, no Blocked run ever starts automatically.
- **What resets the count.** Only your Run or Unblock (desktop app, CLI, API or a DevCraft Manager `RunFeature` or
  `UnblockFeature` directive), and the four stage changes (a completed step, Move to Approval, a manual move from
  Implementation, Return to Implementation). A Block, an agent's Unblock, a comment or a new commit never resets it.
- **Run on a blocked Feature** starts a Blocked run even if that block already had one. It is refused with the reason
  when there is no Blocked agent, the working copy is quarantined, or the Feature has no working copy. A Run that waits
  for a free slot shows as queued. Every Unblock clears a Run that was never used, so it never carries over to the step.
- **Level None.** Every Blocked run at level None follows your Run, and Run resets the count, so the limit never stops
  anything there.
- **A restart** never adds attempts: a Blocked run released by a service stop or restart may start again only within
  the limit.
- **Why a blocked Feature is not moving.** The Board, Feature details and the CLI show one reason: waiting for Run, Run
  queued, no Blocked agent, limit reached, copy quarantined, Blocked run running, or awaiting operator (a Blocked run
  already tried this block, or there is no working copy). At level None the limit is never the reason shown, because it
  does not bind there.

**The Claude Code wait signal.** For Feature runs of `claude` on macOS and Linux, DevCraft adds
`--disallowedTools AskUserQuestion` and a per-run `--settings` file, in that order (`--disallowedTools` takes several
values, so the single-value `--settings` always comes last). The settings run a small DevCraft-written hook script from
the private runs folder: `Stop` records the agent's last message, `UserPromptSubmit` (anything you type) clears the
markers, `PreToolUse` and `PostToolUse` (the agent working again, for example after you answer a permission prompt)
clear the wait marker, and `Notification` for `idle_prompt`, `permission_prompt` or `elicitation_dialog` writes a wait
marker if none stands. A wait marker that stands for 5 minutes (a constant, not a setting) with no input from you, on a
run that has not reported, is a confirmed wait; a marker written again restarts the 5 minutes, even between two loop
passes. Then DevCraft saves the last message, sanitized and labelled as the agent's last message, stops the session with the
normal stop sequence, and ends the run with `InputWait`. Claude Code sends `idle_prompt` about 60 s after a turn ends,
so a confirmed wait comes about 6 minutes after the agent stopped. A long build or tool call never writes a marker and is
never stopped by this. A report that arrives first always wins. The hook files are removed when the run ends. Verified
with Claude Code 2.1.337.

**Timeout only.** These have no verified wait signal and end only at the timeout: Codex, every run on Windows, a Claude
Code system whose interactive arguments already pass `--settings` or `--bare` (DevCraft logs this once per run), and the
Claude Code workspace trust dialog (no hook fires before it is answered).

**What DevCraft stops.** DevCraft signals only processes it can prove are part of that run's session. The process must
have the same session id and the same user, and it must carry the run's `DEVCRAFT_RUN_ID` or be the verified supervisor
itself. A reused process id is never signalled. DevCraft never kills the terminal application. On Linux under systemd, each terminal
starts in its own `systemd-run --user --scope`, so stopping the service never takes a terminal application (and the
operator's or AI Assistance windows in it) down with the service's cgroup. Runs started by an earlier
version have no recorded identity. They are never signalled: a live one is left to finish, and the rest are released.
Their windows stay open once after the upgrade.

**AI Assistance windows are never closed or stopped.** That covers windows opened from AI Assistance (Ask AI),
on any service stop or restart.

**Quitting the desktop app does not stop agents.** The service, and the runs it supervises, keep running when the
DevCraft window closes. Only an explicit Stop (Settings > Service, or `devcraft service stop`) stops them.

## Agent system arguments

The terminal runs the agent system's **Interactive arguments**. For Claude Code that is
`--dangerously-skip-permissions`, so a Full-level run can work without stopping at permission prompts. If you remove
that permission mode, an unattended run waits at its first prompt until it times out.

## Service manager settings

New installs of the service get stop timeouts that leave DevCraft time to stop its agents:

- systemd user unit: `KillMode=mixed` (only the service gets the stop signal, so it can stop its sessions itself) and
  `TimeoutStopSec=60`.
- launchd plist: `ExitTimeOut` 60. *[unverified]*
- Windows: `devcraft service stop` asks the service to stop through the API, waits up to 60 s, and only then ends the
  process. *[unverified]*

An existing install gets these settings the next time you run `devcraft service install`.

## Limitations

- Terminal profiles set to keep windows open after exit leave the window open (Linux, see above).
- macOS Terminal and iTerm2 need Automation consent before DevCraft can close their windows. *[unverified]*
- The Windows supervisor, Job Object and window close are *[unverified]*.
- On Windows the "graceful" `taskkill /T` before the forced one may be a no-op (see above). *[unverified]*
- A service stop forces sessions and closes their windows in parallel, so many sessions still fit in the stop budget;
  each macOS window close can still take several seconds. *[unverified]* on macOS.
- On the first upgrade from an earlier beta, windows opened by the old version are not closed by DevCraft. Close them
  yourself once.
- Open in Terminal and Open in VS Code on macOS and Windows are *[unverified]* end to end; their launch forms are
  unit-tested.

## Smoke runbook

### Linux (automated)

`scripts/smoke-terminals.sh` runs every case against an **isolated** DevCraft instance on port 5617, with its own data
folder, API token and a stub agent. It never touches your installed service, port 5517 or `~/.DevCraft`, and it refuses
`--allow-live` and `--port`.

1. Build: `dotnet build DevCraft.slnx -c Release`.
2. Check prerequisites without opening a window: `scripts/smoke-terminals.sh --check`.
3. Run the cases for each terminal you want to check: `scripts/smoke-terminals.sh --terminal ptyxis`, then
   `--terminal gnome-terminal`. The script starts the isolated instance itself with `scripts/smoke/start-instance.sh` (a
   transient `systemd-run --user` unit named `devcraft-smoke`) and stops it at the end; `--keep` leaves it running and
   `--case <n>` runs one case. Each case prints PASS or FAIL with its evidence. After each case the script checks that
   no process with the run's `DEVCRAFT_RUN_ID` remains. The cases are:
   1. normal completion (window opens, report, window closes, next stage opens);
   2. the agent ignores the stop and is forced;
   3. the window is closed before the report (run `Failed`, Feature Blocked);
   4. two concurrent runs, each stopped on its own;
   5. service stop (both windows close, runs `Released`, an unrelated terminal window stays open);
   6. kill -9 of the service, then restart (leftovers reconciled);
   7. preferred terminal honoured, and the fallback note;
   8. an AI Assistance window survives a service stop.
4. Manual step: type into a running window and confirm the run's state does not change.
5. Paste the output into the release notes' smoke table.

### macOS and Windows (manual checklist) *[unverified]*

The automated script is Linux only: it reads `/proc` and uses `systemd-run`. On macOS and Windows, walk the same eight
cases by hand against a second DevCraft instance so the installed service is never stopped:

1. Build the branch, then start its service from a terminal with `DEVCRAFT_APPCONFIG` pointing at a copy of
   `AppConfig.json` whose `Api.Port` is `5617` and whose `DataFolder` is an empty temporary folder. Set
   `Automation.StopGraceSeconds` to `5` so stops are quick to watch.
2. Point the CLI or the UI at port 5617, register `scripts/smoke/stub-agent.sh` (macOS) as the agent system's
   executable with `--data <temporary folder>` as its arguments (it reads `<folder>/api-token`, so link the instance's
   token there), or use a real agent CLI on Windows, and create a throwaway Project and Work Item at the Full level.
3. Walk cases 1 to 8 above. For each, record what the window did and the run's outcome and end reason from
   `GET /api/runs/{id}`. "Service stop" is `POST /api/service/stop` to port 5617; "kill -9" is Activity Monitor's Force
   Quit or Task Manager's End task on the DevCraft.Service process, then start it again.
4. Check that no process with the run's `DEVCRAFT_RUN_ID` is left (`ps eww` on macOS, Process Explorer on Windows) and
   that the terminal application itself is still running.
   - Windows: in case 1, note whether the agent ends within a second of the report (the graceful `taskkill /T` worked)
     or only after about 5 seconds (it was a no-op and `/F` ended it).
   - macOS: in case 6, close the agent window while the service is down, open a new Terminal window, then start the
     service: the new window must stay open.
5. Record the results, or a waiver, in the release notes' smoke table.

The script reads the instance's API token from its data folder when it calls the API, and never prints it.
