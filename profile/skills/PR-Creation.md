# Skill: PR Creation

## Intent

Tell the DevCraft implementation agent how to write the pull request title and description it returns. DevCraft
creates the pull request itself with `gh pr create`; the agent never does.

## Triggers

DevCraft gives this skill to the implementation agent of every Feature.

## Inputs

- The Feature context from the Local DevCraft API (Work Item `titleId`, name, external URL, documents, log).
- The commits on the Feature branch (`git log <base>..HEAD`, `git diff --stat <base>...HEAD`).

## Workflow

1. Title: `[<titleId>] - <Short name for the PR>`. The short name is an imperative phrase of at most 60 characters,
   for example `[PROJ-482] - Add the feature board`.
2. Description, in Markdown, in this order:
   - `## Summary`: two to four sentences on what changed and why, in the operator's terms.
   - `## Work Completed`: bullets of user-visible behavior and notable internal changes.
   - `## Files Changed`: one bullet per changed file (or tightly related group): `path` - what changed and why.
   - `## Testing`: the commands run and their results (tests added, red and green evidence).
   - `## Source`: a link to the source ticket when the Work Item has an external URL (ADO, Jira, Trello); otherwise
     say it is an ad hoc Work Item.
   - `## Notes for Reviewers`: risks, follow-ups, anything deliberately left out.
3. Keep it factual; do not claim tests passed unless you ran them.

## Output / Done Definition

The implementation agent reports `prTitle` and `prDescription` (and `branch`) through `complete-implementation`.
