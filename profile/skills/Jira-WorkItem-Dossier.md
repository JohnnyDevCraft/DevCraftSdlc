# Skill: Jira WorkItem Dossier

## Intent

Read one Jira issue, without changing it, and return its title, description, acceptance criteria, reproduction steps
and a dossier that gives a DevCraft agent everything it needs to start the work.

## Triggers

DevCraft runs this skill when the operator imports or refreshes a Work Item whose system is `Jira`.

## Inputs

- The issue URL or key pasted by the operator (for example `https://example.atlassian.net/browse/PROJ-482` or
  `PROJ-482`).
- The tools already signed in in the operator's shell. DevCraft stores no tracker credentials. Prefer `jira`
  (jira-cli: `jira issue view PROJ-482 --raw`) or `acli`. Otherwise use the REST API with `curl`
  (`GET https://<site>/rest/api/3/issue/<key>?expand=renderedFields`) and the environment variables
  `JIRA_EMAIL` and `JIRA_API_TOKEN`.

## Workflow

1. Work out the site and the issue key from the reference.
2. Read the issue: type, status, priority, summary, description, acceptance criteria (a custom field or a section of
   the description), steps to reproduce, labels, components, fix versions, epic or parent, subtasks, linked issues,
   development information (branches, commits, pull requests) and comments.
3. Read the epic or parent summary when there is one, for context.
4. Convert Atlassian Document Format or rendered HTML to Markdown.
5. Never update, comment on, or transition the issue.

## Output / Done Definition

Report through the DevCraft import call with:

- `externalId`: the issue key; `externalUrl`: the browse URL.
- `title`, `description`, `acceptanceCriteria`, `reproSteps` (Markdown; omit fields that are empty).
- `dossier`: Markdown with these sections: Summary; Type, Status, Priority and Ownership; Description; Acceptance
  Criteria; Repro Steps (bugs); Epic, Parent and Linked Issues; Linked Code; Discussion (dated, condensed); Open
  Questions.
