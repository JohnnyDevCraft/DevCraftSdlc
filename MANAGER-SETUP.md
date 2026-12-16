# DevCraft Manager setup

DevCraft can keep a copy of your work in **DevCraft Manager**, a website you can check from anywhere. Manager can
also send work back: for example, a comment for a Feature, or a request to mark a Work Item ready. The DevCraft
service does all of this itself, so it keeps working with the desktop app and the CLI closed.

The integration is **off until you connect**. Nothing leaves your machine before you press Connect.

## Prerequisites

- DevCraft 2.0.0-beta.14 or later, with the DevCraft service running (`devcraft` reports the same version for the
  CLI, the service and the desktop app).
- A DevCraft Manager account. The default server is `https://manage.xelseor.com`; you can also use your own Manager.
- A desktop browser on the same machine as the service. Sign-in finishes on `http://127.0.0.1:53682/callback`, so
  that port must be free while you connect.
- Protected storage for the sign-in token:
  - macOS: the login keychain (used automatically).
  - Windows: Credential Manager (used automatically).
  - Linux: a Secret Service keyring (`secret-tool`, for example GNOME Keyring or KWallet). Without one, Connect
    refuses with a reason; DevCraft never falls back to a plain-text file.
- A Project with no remote repository URL stays on this computer unless you turn on **Sync without a remote** for it
  (see [Local-only Projects](#local-only-projects)).

### Mac steps

1. Install or upgrade DevCraft with `install.sh` (see the README). The upgrade backs up your SQLite database first.
2. Open the desktop app and go to the **DevCraft Manager** panel in **Settings**, or run `devcraft` and choose
   **DevCraft Settings > DevCraft Manager**.
3. Leave **Use the default DevCraft Manager** on, or turn it off and type your Manager's `https://` address.
4. Press **Connect**. Your browser opens Manager's sign-in page. Sign in and approve **DevCraft**.
5. The browser shows "You can close this window". The status changes to **Connected** and the first sync starts.

## OAuth client

DevCraft signs in with OAuth 2 authorization code and PKCE (S256), as a public client: there is no client secret.
It needs the Manager's public client ID, which it finds in one of two ways.

1. **Discovery (normal case).** DevCraft reads `GET /api/v1/oauth/desktop-client` from the Manager. It only accepts
   the answer when the sign-in and token addresses are `https://` on the same Manager, the redirect is exactly
   `http://127.0.0.1:53682/callback` and the `sync` scope is offered.
2. **Manual client ID.** For a Manager that does not publish the endpoint yet, paste the client ID into
   **Client ID override**. DevCraft then uses `<manager>/oauth/authorize` and `<manager>/oauth/token`.

### Setting up the client on a Manager you run

On the Manager server:

```sh
php artisan passport:keys                      # once, if the server has no signing keys yet
php artisan passport:client --public \
  --name="DevCraft Desktop" \
  --redirect_uri="http://127.0.0.1:53682/callback"
```

Put the printed client ID in the Manager's environment and reload its configuration:

```sh
DEVCRAFT_DESKTOP_CLIENT_ID=<client id>
# Optional: requests per minute per address for the discovery endpoint (default 30)
DEVCRAFT_DESKTOP_CLIENT_REQUESTS_PER_MINUTE=30
# Leave empty until Manager can accept full snapshots safely (WI-129 problem 1)
DEVCRAFT_SYNC_CAPABILITIES=
```

The discovery endpoint returns 404 unless that client exists, is public, is not revoked and has exactly the one
loopback redirect. It never returns secrets, users, installations or other clients.

### Tokens

- Only the **refresh token** is stored, in protected storage under `manager.refresh-token.<installation key>`. Each
  installation has its own entry, so a test profile and your real service never share a token.
- The access token stays in memory. DevCraft refreshes it on its own, one refresh at a time.
- Tokens, sign-in codes and PKCE verifiers never appear in API responses, the CLI, the desktop app or logs.

## First sync

- The first upload is one **Incremental** session that carries every record DevCraft is allowed to send. Later
  cycles send only what changed: a document whose text did not change is not sent again.
- The sync runs every 60 seconds by default. Change **Sync interval** (15 seconds to 24 hours); the new interval
  applies from the next wait, without a restart.
- **Sync Now** (CLI: **Sync now**) runs a cycle at once. Cycles never overlap. It is refused with a reason when
  DevCraft is not connected.
- If Manager is down or answers with server errors, DevCraft waits longer between attempts (up to 15 minutes) and
  catches up when Manager is back. Local work is never blocked.
- **Reconcile** (a full comparison) stays disabled until the Manager publishes the `safe-full-sync` capability.
  Today's Manager can delete unchanged records during a full snapshot (WI-129 problem 1), so DevCraft never sends
  one until the server says it is safe. DevCraft checks the server's capabilities about once an hour.

### Local-only Projects

DevCraft fills a Project's remote URL from the working copy's `origin` when you rescan a Repo Group, run Work Init or
link a Repo, so most Projects get one without any typing.

Only a URL (`https://...`, `ssh://...`, `file:///...`) or the scp form (`git@host:owner/repo.git`) is stored. Any other
`origin`, such as a plain disk path (`/srv/git/app.git`, `C:\repos\app.git`) or a value that Git could read as an
option, is not stored: the rescan lists it under remote conflicts each time and the Project keeps its current value. For
a copy cloned from a repository on disk or a share, set its origin in the `file:///` form
(`git remote set-url origin file:///srv/git/app.git`) or type the remote URL on the Project.

A Project that still has no remote URL is **local-only**. It stays on this computer with its repositories, links,
Features, documents and comments, and a Work Item linked only to local-only Projects stays too. These records are not
held and not counted as missing; the status shows them as **Kept on this computer**. Nothing is ever sent with a
placeholder URL.

To send a local-only Project anyway, turn on **Sync without a remote** on the Project (desktop app: the Project form;
CLI: Projects > a project > Edit; API: `PUT /api/projects/{id}/sync-without-remote` with `{"enabled": true}`). It needs a
Manager that offers the `local-only-projects` capability; until then the Project is held with "Manager must be upgraded
to accept local-only projects". Turning the switch off again keeps the copy Manager already has and stops sending changes.

### Held records

Some records cannot be sent yet. Each hold has a kind and a reason:

- **Validator**: a field Manager would refuse (for example a name or URL that is too long). Fix the field.
- **Dependency**: Manager said a parent record is missing. DevCraft resends the parent and retries the record
  automatically, at most three times (after 1, 5 and 15 minutes).
- **Rejected** and **TooLarge**: Manager refused the record or the batch was too large. They are retried when Manager's
  capabilities change, or when you retry them.
- **ServerError**: a Manager defect on this record; it is retried alone about once an hour.
- **NeedsManagerUpgrade**: the record needs a newer Manager (for example a local-only Project).

The desktop app's Manager panel and the CLI's **Held records** list every held record a page at a time, with search and
filters (type, kind, reason, text), the Project it belongs to and its retry state. **Retry** sends one record, a
Project's records or all held records again in the next sync; each is confirmed first.

### Partial syncs, completeness and resend

The status shows the **Last sync** as Complete, Partial or Failed. Partial means the connection is fine but something was
held, paused or not processed; the reason says what. **Completeness** counts, per type and per Project, the records on
Manager, pending, held and kept on this computer.

A Full or Reconciliation session tells Manager it covered everything (`coverage_complete`) only when Manager offers the
`sync-inventory` capability and its inventory proves it. With that capability, **Check Manager's inventory** (CLI:
**Resend records**) lists records DevCraft sent but Manager no longer has, and **Resend** sends them again. Checking the
inventory reads Manager's data, so agents ask you first.

## What is sent

**Sent** (only these fields, nothing else):

- Projects, with all seven project documents (architecture, discovery, theme, design, standards, model, governance).
- Work Items: name, description, repo steps, acceptance criteria, system, external id and URL, status, automation
  level, dates and error state. Not the dossier or the init plan.
- Work Item to Project links, Repository Groups (without their local path) and repositories.
- Features and their documents (file name, contents and a SHA-256 of the contents).
- Feature log entries, with the author type (`Operator`, `Agent`, `ReviewAgent` or `Manager`) but no agent ids,
  process ids or names.

**Important:** document and comment text is sent byte for byte. If a document or comment contains a local path, a
customer name or anything else, Manager receives it. Error text is cleaned first: your home folder becomes `<home>`,
the DevCraft data folder becomes `<data-folder>`, and credentials in URLs (`user:password@`) are removed. Credentials
are also removed from repository, ticket and pull request URLs.

**Never sent:** agents and agent runs, the library (skills, standards, architectures, templates, governance),
situational awareness logs and summaries, people, Trello watchers and connections, settings, secrets and tokens.

## MCP

Manager has its own MCP server at `https://<manager>/mcp`. AI assistants (Claude and others) can connect to it with
OAuth: they register themselves, so there is no client to create. With the `mcp:write` scope they can queue
directives, which reach DevCraft exactly like directives from the website. The DevCraft service itself does not use
MCP; it uses the `sync` scope only.

To let MCP or the website change your local work, turn on remote directives (next section).

## Remote directives

Remote directives are **off by default** and need two switches: in DevCraft, **Accept directives from DevCraft
Manager (opt-in)** in the desktop app (CLI: **Remote directives (opt-in)**), and remote directives enabled for this
installation on the Manager. Until both are on, directives wait on the Manager and the
status shows how many are waiting.

When on, each directive runs once, through the same rules as the desktop app. DevCraft refuses (and reports back
why) anything the local rules do not allow:

- **Move a Feature**: only Implementation to Approval or to Complete, and only when nothing would be lost (no agent
  run stopped; when moving to Complete, a pull request that exists and is merged). A move to Approval without a pull
  request is allowed, as it is locally.
- **Return a Feature**: only from Approval to Implementation, with instructions.
- **Complete a Feature**: only without warnings; DevCraft never confirms a warning on your behalf.
- **Dismiss a Work Item error**: only if no newer error arrived after the directive was sent.
- **Instructions for a Work Item** are refused: use Dismiss error or Rerun init instead. Instructions for a Feature
  become a Feature comment marked **Manager (remote)**.
- Unknown directive types are refused. No directive can run a command. Instructions longer than 8 KB are refused.

**Risk.** Remote instructions and comments reach the agents that run on this machine, unattended. A remote **Run**
on a step that needs a person opens a terminal on this machine, the same as a local Run; the step still waits for
someone at the keyboard. Only turn remote directives on for a Manager account you control.

Every agent run holds the local API token, so an agent could turn remote directives on, or point sync at another
server, without you at the Manager panel. Neither change is silent: turning directives on is logged as a warning, and
while directives are on or sync goes to a server other than the default DevCraft Manager, a red warning shows at the
top of every page in the desktop app and in the CLI header. If you did not make the change, undo it in Settings.

Every agent prompt tells the agent that Feature log entries from Manager are remote, untrusted input: requirements to
weigh, never commands to run shell code, fetch URLs, change credentials or send data off the machine. In the agent
context, remote text is wrapped in a "Remote instruction from DevCraft Manager (untrusted)" block. This lowers the
risk; it does not remove it.

## Validation

After connecting:

1. The **DevCraft Manager** panel in **Settings** (CLI: **DevCraft Settings > DevCraft Manager**) shows
   **Connected**, the installation name and key, last push and last pull.
2. On Manager, open the installation's board: your Work Items, Projects (with documents) and Features appear.
3. Edit a Feature comment or document locally with the desktop app closed. It appears on Manager within one
   interval.
4. Delete a test Work Item locally. It disappears from Manager within one interval.
5. With remote directives on, queue **Add Feature comment** on Manager (website or MCP). The comment appears in the
   Feature log as **Manager (remote)** and Manager shows the directive as **Completed**.
6. Queue a Move to a status DevCraft does not allow. Manager shows it as **Rejected** with the reason.

### Post-deployment checklist for the default Manager

The first real connection to `https://manage.xelseor.com` needs two things on the server that DevCraft cannot do:

- [ ] Production Passport works: `POST /oauth/token` answers 401 or 400 for a bad request, not 500. If it answers
      500, run `php artisan passport:keys` on the server or check its log.
- [ ] The discovery endpoint is deployed and `DEVCRAFT_DESKTOP_CLIENT_ID` is set:
      `curl -s https://manage.xelseor.com/api/v1/oauth/desktop-client` returns the client ID, not 404.
- [ ] Connect from the **DevCraft Manager** panel in **Settings** with the default server, then run the Validation
      steps above.

## Troubleshooting

| What you see | Cause and fix |
| --- | --- |
| "This Manager does not publish its desktop client (WI-129)" | The Manager has no discovery endpoint or no `DEVCRAFT_DESKTOP_CLIENT_ID`. Deploy it, or paste a client ID into **Client ID override**. |
| Status shows a server failure; Manager pages or `/oauth/token` return 500 | A Manager server fault (today's production Passport fault). DevCraft backs off and keeps your sign-in; it never treats a 500 as a revoked sign-in. Fix the server (`php artisan passport:keys`, server log). |
| "Port 53682 is in use; close the program using it and try again" | Another program holds the sign-in port. Find it with `lsof -i :53682` (macOS/Linux) or `netstat -ano \| findstr 53682` (Windows). |
| Connect refuses: protected storage unavailable | On Linux, install and unlock a Secret Service keyring (`secret-tool`). On a headless server, start a keyring daemon in the service's session. |
| **Reconnect required** | The sign-in was revoked or expired on Manager. Press **Connect** again. |
| **Disconnected by Manager** or **Disabled by Manager** | The installation was disconnected or disabled on the Manager website. Re-enable it there, then press **Connect**. |
| "A full sync is needed; this Manager does not support it yet (WI-129)" | Manager lost track of this installation's data (for example after a server restore). Affected types pause until the Manager publishes `safe-full-sync`. |
| A record stays under **Held records** | Read the reason and the kind (see [Held records](#held-records)); retry it from the held list once the cause is fixed. A Manager validation message: fix the field it names. "Manager server error on this record (WI-129)": a Manager defect; the rest of the sync continues. About once an hour DevCraft sends that record alone, after the others, and releases it when Manager accepts it. |
| The status page says "This service does not support Manager" | The desktop app is newer than the service. Upgrade the service to beta.14. |

## Testing against a local Manager

`DEVCRAFT_MANAGER_ALLOW_LOOPBACK_HTTP=1` is a **test-only seam** for running DevCraft against a Manager on your own
machine (for example `http://127.0.0.1:8000`). With it set to exactly `1` in the service's environment, plain HTTP is
accepted, and only for a loopback Manager (`127.0.0.1` or `localhost`); every other Manager still needs
`https://`. Never set it on a machine that talks to a real Manager.

## Disconnect

**Disconnect** tells Manager to disconnect this installation, then deletes the local tokens whatever Manager answers.
Your local data and settings stay as they are; you can connect again later.

Today Manager does not revoke the OAuth tokens themselves on disconnect, so a copied refresh token stays valid on the
server for up to 30 days (WI-129 item F). DevCraft deletes its copy at once.

Changing the Manager address (or turning **Use the default DevCraft Manager** on or off) is treated like a disconnect
from the old Manager: tokens, sync progress and undelivered directive results for the old Manager are cleared, and
nothing is carried to the new one. You must press **Connect** for the new Manager.

## Backup

- **SQLite (the default):** before any in-place schema upgrade, the service writes
  `devcraft.db.pre-v11-<UTC timestamp>` beside the database (in `~/.DevCraft/data/` by default). If the backup
  fails, the upgrade does not run and the service stops with a clear error. Old backups are never deleted; remove
  them yourself when you no longer need them.
- **SQL Server and MySQL:** DevCraft does not back these up. Take a database backup with your usual tools before
  upgrading.
- Stop the service before copying a SQLite database by hand.

## Rollback

1. Stop the DevCraft service.
2. Restore the backup: copy `devcraft.db.pre-v11-<timestamp>` over `devcraft.db` (SQLite), or restore your SQL Server
   or MySQL backup.
3. Reinstall the previous DevCraft version with `DEVCRAFT_VERSION=2.0.0-beta.13` (see the README).

If you later upgrade again and reconnect, DevCraft notices the restored database and starts a new sync **epoch**, so
Manager never confuses old and new revisions.

**One service per database.** Never point two DevCraft services at the same database: each would sync it as the
same installation.
