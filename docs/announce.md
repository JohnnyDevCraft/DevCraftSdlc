# DevCraft Announce

DevCraft Announce speaks Work Item and Feature status changes aloud, so you can follow the work without watching the
Board. It uses the operating system's own speech at the system voice, rate and volume. It is **off by default**.

Items marked *[unverified]* have not yet been checked on that platform. The smoke tests at the end show how to check them.

## Turning it on

- **UI:** Settings > DevCraft Announce > "Speak status changes".
- **CLI:** DevCraft Settings > DevCraft Announce > Turn Announce on or off (a pre-filled yes/no form).
- **API:** `announce.enabled` in `PUT /api/settings` (`AppConfig.json`: `"Announce": { "Enabled": true }`).

The setting applies at once; no service restart is needed. Turning it off stops the current automatic announcement and
clears the queued ones. A Test Announcement that is queued or playing is not cleared.

There are no voice, rate, volume, pitch or language settings. Change those in the operating system.

## Who speaks

Only the DevCraft service speaks. It runs in your signed-in session, so it can reach your speakers without an open Board.
The UI and the CLI never speak, so several open clients do not cause duplicate speech. Announcements play one at a time;
a burst of related changes (an agent report, the Feature transition it causes and the Work Item roll-up) becomes one
sentence.

## What it says

Each announcement names the Work Item once, says what happened, adds the agent's own short summary when it gave one, and
ends with what happens next. The next step comes from the same rules the automation loop uses, so it never says a run
"has started" before it has. Examples:

- "Work item 123, Login API: Research is complete. I found two potential risks. Planning will begin automatically."
- "Work item 123, Login API: Planning is complete. Analysis is gated. Press Run to continue."
- "Work item 123, Login API: Research is complete. When you're ready, press Run to begin Planning." (automation level None)
- "Work item 123, Login API: Planning is complete. Analysis will start automatically when an agent slot becomes available."
- "Work item 123, Login API: Implementation is blocked. I need a decision about the authentication approach. It needs
  your decision. Review the questions in the Feature log."
- "Work item 123, Login API: Implementation is complete. DevCraft is preparing the pull request."
- "Work item 123, Login API: The pull request is ready for review and approval. Review agents Security and Style will
  review it."
- "Work item 123, Login API: Work item 123 is complete. All of its features are closed: 2 complete and 1 canceled."
- "DevCraft imported 5 new work items from Trello."

Changes from every source are spoken: agent reports, the automation loop, your own actions in the UI or CLI, the Trello
watcher, DevCraft Manager directives and Work Item roll-ups. The v1 project import is history and is never spoken.

Agents add the spoken summary with an optional `announce` field on their outcome reports (one to three plain sentences).
DevCraft removes Markdown, links, URLs and control characters and caps it at 300 characters before speaking it. The
whole announcement is capped near 450 characters.

## Availability

Settings shows one of three states:

| State | Meaning |
|---|---|
| Unavailable | DevCraft cannot speak here. The reason and what to do are shown. Test Announcement is disabled. |
| Detected | The speech command was found, but no playback has finished yet. |
| Verified | The last playback finished without error. |

**Verified does not mean anyone heard it.** DevCraft can see that the speech command finished without error; it cannot
see the volume, the output device or whether the sound reached you. Use Test Announcement to check.

While the state is Unavailable, opening the status (Settings, the CLI screen or `GET /api/announce/status`) checks again,
so a fix shows without a restart. A speech failure is written to the service log and never stops the workflow.

## Platforms

### macOS

DevCraft runs `/usr/bin/say` with no arguments and passes the text on its standard input. Choose the voice in System
Settings > Accessibility > Spoken Content. Turning Announce off stops `say` at once.

### Windows *[unverified]*

DevCraft runs Windows PowerShell 5.1 by its full path
(`%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe`) with one fixed script that uses `System.Speech`. The text
travels only in the `DEVCRAFT_ANNOUNCE_TEXT` environment variable of that process, never on the command line or in the
script. No console window opens. Set the default voice in Settings > Time & language > Speech. Turning Announce off stops
the speech process at once.

### Linux *[unverified]*

Linux support is best-effort, for a desktop session with Speech Dispatcher installed. DevCraft does not install it.
Install `speech-dispatcher` and a voice (for example `espeak-ng`) with your package manager, then check with
`spd-say "test"`. DevCraft runs `spd-say --wait -- <text>`. It never uses `spd-say`'s pipe mode or its stop and cancel
options, because those stop speech for every application, including screen readers. For the same reason, when you turn
Announce off on Linux the sentence being spoken finishes; nothing after it is spoken.

## Privacy

Announcements are spoken locally and are not sent anywhere. On Linux the text is an argument of the `spd-say` process
while it speaks, so other users of the same computer can see it in the process list.

## API

- `GET /api/announce/status`: `enabled`, `backend`, `availability`, `reason`, `guidance`, `lastResult`, `lastError`.
- `POST /api/announce/test`: queues "This is DevCraft Announce. Speech is working." and answers 202, or 409 with the
  reason and guidance when speech is Unavailable. It works while Announce is off, changes no setting and creates no
  workflow event.
- The `announce` event on `GET /api/events` follows toggles and availability changes.

## Smoke tests

Run these on each platform. Record the result in the pull request.

1. Settings > DevCraft Announce shows Detected (or Unavailable with guidance, on a computer with no speech).
2. Press Test Announcement: you hear "This is DevCraft Announce. Speech is working." and the state becomes Verified.
3. Turn Announce on, then move a Feature (for example Implementation to Approval). One sentence is spoken.
4. Make two quick changes on two Work Items: the announcements play one after the other, never over each other.
5. Start a long announcement and turn Announce off while it plays: on macOS and Windows it stops at once; on Linux the
   sentence finishes and nothing more is spoken.
6. Turn Announce off and press Test Announcement: it still plays, and Announce stays off.

Checked on macOS without sound during implementation: the `say` stdin path writes audio with `say -o`, canceling kills
`say`, and the service reports Detected with Announce off by default. Steps 2 to 5 need someone listening.
