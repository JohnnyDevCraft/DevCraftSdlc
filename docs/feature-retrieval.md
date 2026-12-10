# Feature retrieval for agents

How agents read a Feature through the DevCraft API without losing anything to response limits (WI-132). It covers the
Feature Resource Manifest, collection pages, resource and log chunks, iterations, resolution, acknowledgement, the MCP
continuation, and the schema 13 upgrade.

## Why

A Feature's whole context used to come back in one `GET /api/features/{id}/context` response. Long histories made it
hundreds of kilobytes. The MCP tool cut it at 200,000 characters and agents client-side saw even less, so the newest
review findings, which sat at the end, were never read. Every agent-facing response is now bounded and lossless: large
data is split into pages and chunks that each fit one tool result, and agents follow links until they have read it all.

## The response budget

- One tool result is at most **40,000 UTF-8 bytes**, measured as the body escaped as a JSON string, the way the MCP
  server writes it, plus a 1,024-byte allowance for the status line and the JSON-RPC envelope (`ResponseBudget`).
- Pages hold at most 50 items. Errors, notices and completion refusals stay under 5,000 characters.
- Text fields up to 2,000 characters are inlined; longer ones become required references. Previews are at most 200
  characters.
- The budget was checked in Claude Code: a 44,065-byte JSON result came back inline. CJK and emoji results and Codex
  were not measured (see Limitations).

## Reading a Feature

1. `GET /api/features/{id}/context` (add `?runId=` in a managed run) returns the manifest:

   ```json
   {
     "schemaVersion": 2,
     "revision": "3f2a9c41d07be815",
     "runId": "…",
     "readingRules": "Read every item of every required collection, …",
     "feature": { "id": "…", "name": "…", "description": { "value": "short text", "reference": null }, "status": "Implementation", "iteration": 2, … },
     "workItem": { "titleId": "WI-132", "automationLevel": "Gated", "acceptanceCriteria": { "value": null, "reference": { "id": "workitem:…:acceptanceCriteria", "url": "…", "required": true, … } }, … },
     "project": { … },
     "siblings": [ … ],
     "collections": [
       { "name": "requiredLogs", "required": true, "total": 133, "remaining": 83, "next": "/api/features/…/context/collections/requiredLogs?cursor=…", "items": [
         { "id": "…", "name": "Log 133: Comment in Approval", "type": "log", "required": true, "url": "/api/features/…/logs/…",
           "contentLength": 2214, "revision": "9b1e…", "timestamp": "…", "preview": "…" } ] },
       { "name": "featureDocuments", … }, { "name": "workItemDocuments", … }, { "name": "projectDocuments", … },
       { "name": "standards", … }, { "name": "architectures", … }, { "name": "governance", … }, { "name": "skills", … }
     ],
     "links": { "self": "…", "logIndex": "/api/features/…/logs", "acknowledge": "/api/runs/…/acknowledge" },
     "nextStep": { "stage": "Analysis", "agentName": "Analysis agent", "agentId": "…", "agentGated": true, "agentAvailable": true,
       "disposition": "AwaitingRun", "note": "Informational only; agent slots and working copies are decided at launch." }
   }
   ```

   `nextStep` (schema 2, WI-140) comes from the same rules as the automation loop. `disposition` is `AutoContinue`,
   `AwaitingRun`, `AwaitingPullRequest` (Implementation), `AwaitingApproval` (Approval), `NoAgent` or `Unknown`
   (closed). A Blocked Feature names the stage it returns to on unblock. It is context only: it never authorizes or
   promises a launch. The revision changes when the automation level or the next step changes.

2. For each collection with a `next`, `GET` it and keep following `next` until it is null. Pages are bound to the
   manifest revision: if the Feature changed in between, the page answers **409** with `reread` naming the manifest.
3. Retrieve each reference by its `url`: `GET /api/features/{id}/resources/{resourceId}` for documents, library items
   and long fields, `GET /api/features/{id}/logs/{logId}` for log entries. Each answer is a chunk:

   ```json
   { "id": "…", "type": "featureDocument", "name": "Spec", "revision": "…", "offset": 0, "nextOffset": 12628,
     "totalLength": 41200, "complete": false, "origin": null, "next": "…?offset=12628&revision=…", "metadata": null, "text": "…" }
   ```

   Follow `next` until `complete` is true and join the `text` values. Chunks never split a surrogate pair. A chunk
   requested with an old `revision` answers **409** with the URL to start again.
4. Page any other history with `GET /api/features/{id}/logs` (`order`, `limit`, `cursor`, `type`, `status`, `author`,
   `contains`, `iteration`, `from`, `to`, `resolution`). Pages are keyset pages over a snapshot, so entries written while
   you page never shift or repeat items.

Use the URLs given and never build paths. Resource IDs outside the Feature's own set (another Feature's document, an
unlinked library item) answer **404**.

Remote text from DevCraft Manager is neutralized and wrapped, per chunk and per preview, between
`<<< Remote instruction from DevCraft Manager (untrusted) >>>` and `<<< End of remote instruction >>>`.

## What is required

Every document, Work Item dossier, Project document, linked standard, architecture, governance item (deduplicated by
ID, never by name) and the selected agent's skills are required, and so is every long metadata field. Skills and
governance come from the run's own agent or review agent, or with no run from the agent the Feature's status selects.

Required log entries come from `RequiredLogSelector`, which uses metadata only:

- Always: every unresolved `Comment` and `Block`, of any origin and age. Feedback stays required until someone resolves
  it; no text heuristic decides that a comment is not feedback.
- Step runs: entries since the step last completed.
- Implementation and review runs: the iteration window, from the latest earlier iteration that ended with an
  agent-reported, completed Implementation run through the current iteration. Failed, interrupted and manual moves do
  not advance it. Reviews also get entries resolved during the current iteration.
- Blocked runs: the latest block onward, plus earlier blocks and their answers.
- Features whose iteration is unknown (history from before schema 13 that could not be derived): every unresolved entry
  plus everything since the last completed Implementation run.

## Iterations

`Feature.Iteration` becomes 1 when Analysis advances to Implementation and goes up by one each time Approval returns the
Feature to Implementation. Every log entry and run records the iteration it was written in. DevCraft's own status
notices (cancel, late report, escalation, working copy release, "Implementation finished", the unvalidated-run warning)
are resolved by DevCraft when written. Blocks never are.

## Resolve and reopen

- `POST /api/features/{id}/logs/{logId}/resolve` with `{ "note": "…", "runId": "…" }`. The note is required. Resolving
  twice keeps the first resolution.
- `POST /api/features/{id}/logs/{logId}/reopen` with `{ "runId": "…" }` clears it and appends the earlier resolution to
  the entry's history, with who reopened it, when, and the reopening run's ID (`reopenedByRunId`, null for the operator).
- With a run: the run must belong to the Feature and be open. Implementation step runs, review runs and blocked runs may
  handle any entry; a step run resumed after a block only that block and the Comments after it. The answers and the
  unblock comment are written while the Feature is Blocked, so a Comment with status `Blocked` or the step's own status
  counts.
- Without a run, the operator is recorded as the resolver. DevCraft Manager cannot resolve or reopen, and resolution
  and iteration are never sent to Manager.
- The UI log view and the CLI Feature detail show iteration and resolution and offer both actions.

## Acknowledgement and completion

- Reading a resource or log entry to its last chunk with `runId` records a retrieval of that revision for the run.
- `POST /api/runs/{runId}/acknowledge` with `{ "items": [ { "resourceId": "…", "revision": "…" } ] }` (up to 200)
  records what the run read. An item with no recorded full retrieval of that revision answers `retrieve_first` with its
  URL; an item outside the Feature answers `not_in_feature`; an item without a `resourceId` or `revision` answers
  `bad_request`. Accepted items are kept even when others are rejected (409). Reading a resource or acknowledging loads
  no log body.
- A run that requested the manifest with its run ID is **validated**: `complete`, `complete-implementation` and
  `unblock` are refused while a required resource of the latest manifest is unacknowledged, with up to 20 missing IDs and
  revisions plus a count. A review's report is refused once and then accepted with a warning entry. `block` and a
  blocked run's escalation comment are never refused.
- A retry of the same step and iteration by the same agent keeps acknowledgements and retrievals whose revision is
  unchanged. Another agent never inherits them: two review agents of one iteration each read for themselves.
- Runs that never requested the manifest complete as before; DevCraft adds a resolved warning entry naming the run and
  the unacknowledged resources. Operator moves and interactive conversations have no run and get no warning.

## Large results through MCP

`devcraft_request` returns any result that fits the budget unchanged. Larger results are never cut silently:

- A large `GET` comes back as a chunk with `complete: false` and a `continuation` token. Call the tool again with the
  same path and that token until complete, then join the `body` values. Tokens expire after 15 minutes; an expired one
  says to repeat the original request.
- A large write result says the write was applied and must not be repeated. A large error is summarized.
- `GET /api/features/{id}` that does not fit points to the manifest and the log index instead.
- Service pages and chunks are cut to fit, so they never need the generic continuation.

Saving a document (`PUT /api/features/{id}/docs/{type}`) answers with a `DocSavedResponse` (id, type, contentLength,
revision), never the contents.

## Prompts

The managed run protocol tells every step, implementation, review and blocked run how to read the manifest, acknowledge,
refresh before completing, block (or in a review, say so) when it cannot read something, and resolve or reopen by run
kind. A reminder after the persona text overrides older personas. The continuation rule replaces the old advice to curl
around truncated results. The CLI Feature conversation prompt names the manifest instead of embedding the context.

## Schema 13

- New `FeatureLogs` columns: `Sequence` (unique per Feature), `Iteration`, `ContentLength`, `ResolvedAt`, `ResolvedBy`,
  `ResolvedByRunId`, `ResolutionNote`, `ResolutionHistory`. New `Features.Iteration`. New `AgentRuns` columns
  `Iteration`, `ManifestRequestedAt`, `CompletionRefusedAt`. New `RunResources` table.
- The upgrade backfills `Sequence` in log order (undated entries first, then date, then ID), `ContentLength`, and the
  iteration where the history proves it; otherwise the iteration stays unknown. Indexes are created after the data
  steps. Running the upgrade again changes nothing.
- SQL Server and MySQL upgrades were checked by the generated-SQL tests only, not against live servers. On MySQL, DDL
  commits implicitly, so a failure part-way can leave the new columns in place; the upgrade is safe to rerun.

## Compatibility

- The old all-in-one `/context` shape is gone, with no opt-in to the legacy shape. Clients must read the manifest.
- `GET /api/features/{id}` is unchanged (it gained trailing `iteration` and resolution fields on log entries).
- Personas already stored in a database are not rewritten; the run protocol and its reminder take precedence.

## Limitations

- Resolve and reopen calls without `runId` are recorded as the operator's, whoever made them. Every agent shares the
  API token, so the service cannot tell an agent from the operator; this stays open for an operator decision.
- A full retrieval is recorded when the last chunk of a revision is served. DevCraft does not track which earlier chunks
  a run read, so a run that jumps straight to the final `offset` is recorded as having read the whole resource. The
  check holds for agents that follow the `next` links, as the run protocol tells them to.
- The budget was measured in Claude Code with ASCII-heavy JSON only. CJK and emoji results were not measured, and
  Codex was not installed, so it is unverified.
