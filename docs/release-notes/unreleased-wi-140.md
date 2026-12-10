# Unreleased: DevCraft Announce, native speech for status changes (WI-140)

Version `2.0.0-beta.20` in `Directory.Build.props`. No tag or release has been made.

## What changed

- **DevCraft Announce** speaks Work Item and Feature status changes aloud through native speech: `say` on macOS,
  Windows PowerShell with `System.Speech` on Windows *[unverified]*, Speech Dispatcher's `spd-say` on Linux
  *[unverified]*. It is off by default for new and upgraded installations. See `docs/announce.md`.
- New setting `announce.enabled`, in the UI (Settings > DevCraft Announce), the CLI (DevCraft Settings > DevCraft
  Announce) and `PUT /api/settings`. It applies without a restart.
- New routes `GET /api/announce/status` and `POST /api/announce/test`, and an `announce` event on `/api/events`.
- `PUT /api/settings` now returns `restartRequired: false` when only the Announce toggle changed. The UI settings form
  shows "Restart the service to apply" only when a restart is needed, and keeps the current Announce value when it saves.
- Agent outcome reports (`complete`, `complete-implementation`, `block`, `comment`, `unblock`, `work-init`, `import`,
  `fail`) accept an optional `announce` string: the agent's short spoken summary. Agent prompts, the shared preamble, the
  seeded default agents and the API reference describe it.
- The automation loop's per-Feature rules now live in one shared next-action evaluator, used by the loop, the Feature
  manifest and Announce. The loop's behaviour is unchanged.
- The Feature manifest is schema version 2: Work Items carry `automationLevel`, and the manifest has a `nextStep`
  (stage, agent, gated, disposition). Both are part of the manifest revision.

## Upgrading

Nothing to do. Announce stays off until you turn it on. `AppConfig.json` gains `"Announce": { "Enabled": false }` on
first start.
