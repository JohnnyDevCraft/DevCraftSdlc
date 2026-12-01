# Skill: Trello WorkItem Dossier

## Intent

Read one Trello card, without changing it, and return its title, description, acceptance criteria, reproduction
steps and a dossier that gives a DevCraft agent everything it needs to start the work.

## Triggers

DevCraft runs this skill when the operator imports or refreshes a Work Item whose system is `Trello`.

## Inputs

- The card URL or short ID pasted by the operator (for example `https://trello.com/c/AbCd1234/42-card-name`).
- The tools already available in the operator's shell. DevCraft stores no tracker credentials. Use the Trello REST
  API with `curl` and the environment variables `TRELLO_KEY` and `TRELLO_TOKEN`:
  `GET https://api.trello.com/1/cards/<id>?fields=all&checklists=all&attachments=true&actions=commentCard&members=true`.

## Workflow

1. Take the short ID from the card URL.
2. Read the card: name, description, list and board names, labels, due date, members, checklists (with item state),
   attachments and links, and comments.
3. Treat a checklist named like "Acceptance Criteria" (or a section of the description with that heading) as the
   acceptance criteria, and a "Steps to reproduce" section as reproduction steps.
4. Never update, move, or comment on the card.

## Output / Done Definition

Report through the DevCraft import call with:

- `externalId`: the card short ID; `externalUrl`: the card URL.
- `title`, `description`, `acceptanceCriteria`, `reproSteps` (Markdown; omit fields that are empty).
- `dossier`: Markdown with these sections: Summary; Board, List, Labels and Members; Description; Acceptance
  Criteria; Repro Steps; Checklists; Attachments and Links; Discussion (dated, condensed); Open Questions.
