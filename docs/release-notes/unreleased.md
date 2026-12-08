# DevCraft (next version, number TBD): non-blocking agent runs and automated block resolution

Builds on 2.0.0-beta.14. The version number is assigned at release.

## Agent runs never wait for an answer in the terminal

- Every managed Feature run (a step, a Blocked run or a review) gets a mandatory run protocol that overrides persona
  text: operator presence is optional, never ask for or wait for terminal input, report unresolved questions through
  the API, and confirm the report was accepted.
- The opening message says the operator is watching only for sessions you drive (AI Assistance, CLI conversations,
  attended WorkItem Init). Feature runs are told the session may be unattended.
- The built-in Clarification and Blocked personas no longer tell agents to ask in the terminal.

## Automated block resolution, bounded

- After a step blocks, the Blocked agent is told which block it owns (entry id, date and stage), what to review, and to
  unblock with each answer and its evidence. The resumed step is told which block it resumes from.
- New setting `Automation.MaxBlockResolutionAttempts` (default 2, minimum 0, restart needed), in Settings and the CLI
  Automation group. At the limit, automation stops with one entry and waits for you. Only your Run or Unblock (or a
  Manager Run or Unblock directive) and stage changes reset the count.
- Run on a blocked Feature now always starts a Blocked run or is refused with the reason (no Blocked agent, quarantined
  copy, no working copy). It no longer stays latched. Unblock always clears an unused Run.
- A late report from a Blocked run started for an earlier block is ignored. A review run can no longer block its Feature.
- The Board card, Feature details and the CLI show why a blocked Feature is not moving.

## Timeouts and the Claude Code wait signal

- The agent timeout now bounds every managed Feature run, attended or not.
- Claude Code Feature runs on macOS and Linux get hooks that detect the agent sitting at its prompt. After a 5-minute
  grace with no input from you, DevCraft saves the agent's last message (sanitized), stops the session safely, and the
  run ends with the new `InputWait` reason. The agent working again (any tool use, for example after you answer a
  permission prompt) clears the wait, and a new wait restarts the grace. The hook files are removed when the run ends. Codex, Windows, argument sets with `--settings` or `--bare`, and the Claude
  Code trust dialog stay timeout-only. See [docs/terminals.md](../terminals.md).

## Database

- Schema version 12: two new nullable `Features` columns, `ResolutionAttempts` and `ResolutionEscalatedAt`. Upgrades
  from 11 keep all data. SQLite databases are backed up before the upgrade (`devcraft.db.pre-v12-<UTC timestamp>`).
  Back up SQL Server and MySQL yourself.

## Not verified in this release

- SQL Server and MySQL upgrades to schema 12 were checked by generated-SQL tests only, not against live servers.
- Codex, Windows and Linux terminals were not exercised end to end for the new run endings.
