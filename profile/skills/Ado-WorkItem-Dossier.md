# Skill: Ado WorkItem Dossier

## Intent

Read one Azure DevOps work item, without changing it, and return its title, description, acceptance criteria,
reproduction steps and a dossier that gives a DevCraft agent everything it needs to start the work.

## Triggers

DevCraft runs this skill when the operator imports or refreshes a Work Item whose system is `ADO`.

## Inputs

- The work item URL or ID pasted by the operator (for example `https://dev.azure.com/org/project/_workitems/edit/123`
  or `123`).
- The tools already signed in in the operator's shell. DevCraft stores no tracker credentials. Prefer the Azure CLI
  with the DevOps extension (`az boards work-item show --id <id> --org https://dev.azure.com/<org> --expand all`).
  If the Azure CLI is not available, use the REST API with `curl` and a personal access token from the environment
  variable `AZURE_DEVOPS_EXT_PAT`.

## Workflow

1. Work out the organization, project and numeric ID from the reference.
2. Read the work item with relations expanded: type, state, title, description, acceptance criteria
   (`Microsoft.VSTS.Common.AcceptanceCriteria`), repro steps (`Microsoft.VSTS.TCM.ReproSteps`), tags, area and
   iteration paths, parent and child items, linked pull requests and commits, and the discussion comments.
3. Read the parent item's title and description when there is one, for context.
4. Convert HTML fields to Markdown.
5. Never update, comment on, or transition the work item.

## Output / Done Definition

Report through the DevCraft import call with:

- `externalId`: the numeric ID as text; `externalUrl`: the web URL of the item.
- `title`, `description`, `acceptanceCriteria`, `reproSteps` (Markdown; omit fields that are empty).
- `dossier`: Markdown with these sections: Summary; Type, State and Ownership; Description; Acceptance Criteria;
  Repro Steps (bugs); Parent and Related Items; Linked Code (pull requests, commits, branches); Discussion (dated,
  condensed); Open Questions (anything ambiguous a developer would need answered).
