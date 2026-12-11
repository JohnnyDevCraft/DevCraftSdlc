# Unreleased: Feature Resource Manifest and iteration-aware context (WI-132)

First tagged in `v2.0.0-beta.20`; 2.0.0-rc.1 builds on it.

## Agents read whole Features again

- `GET /api/features/{id}/context` now returns a versioned **Feature Resource Manifest**: details, short text inline,
  and references to every document, library item and required log entry. Agents page collections and read each
  resource in lossless chunks that fit one tool result. See [docs/feature-retrieval.md](../feature-retrieval.md).
- New endpoints: collection pages, `GET /api/features/{id}/resources/{resourceId}`, the log index
  `GET /api/features/{id}/logs` and single entries `GET /api/features/{id}/logs/{logId}`.
- The MCP tool never truncates any more. Large results come back as chunks with a `continuation` token, large writes say
  they were applied, and the Feature detail points agents to the manifest.
- Saving a document answers with its ID, length and revision instead of echoing the contents.

## Iterations and resolution

- Each return from Approval starts a new implementation iteration. Agents get the findings of the current and previous
  cycle, and every unresolved finding however old.
- Log entries can be resolved (with a note) and reopened from the UI, the CLI and the API. Implementation agents
  resolve findings they fixed; reviewers reopen ones they cannot confirm. DevCraft Manager cannot resolve.

## Validated completion

- A managed run that reads the manifest with its run ID must acknowledge every required resource before it completes.
  Runs that do not are allowed to complete, with a warning in the Feature log.

## Prompts

- Built-in prompts, seeded personas, AI Assistance and the API reference teach the manifest and the continuation rule.
  Personas already stored in your database are not rewritten.

## Database

- Schema version 13: log sequence, iteration, content length and resolution columns, run iteration and validation
  columns, and a `RunResources` table. Existing logs are backfilled. Back up first (SQLite databases are backed up by the
  upgrade; back up SQL Server and MySQL yourself).

## Breaking change

- The old all-in-one `/context` response is removed, with no opt-in. Custom scripts that read it must read the manifest.

## Not verified

- SQL Server and MySQL upgrades to schema 13 were checked by generated-SQL tests only.
- The response budget was measured in Claude Code with ASCII-heavy results; CJK, emoji and Codex were not measured.
