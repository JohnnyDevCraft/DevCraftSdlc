# System Central Feature Storage

## DevCraft 2.x

The 2.x CLI and desktop app keep Features in the DevCraft service database (Board and Work Items); they neither create nor list file-based features. This file describes the Version 1 file layout that agents in DevCraft mode still maintain by hand, that `devcraft migrate` copies into the database, and that `devcraft -force` repairs in an existing repository.

## Purpose

Store DevCraft feature artifacts in the profile DevCraft folder so multiple repositories can be tracked from one central system-level feature store.

## Storage Location

System Central stores feature data under the profile DevCraft folder:

```text
.DevCraft/
  features/
    projects.json
    {feature-guid}/
      spec.md
      research.md
      tasks.md
      analysis.md
      issues.md
      results.md
```

The `projects.json` file is the system-level index of projects known to DevCraft, and the full feature index for every project and every storage type. Each project entry has:

- `id` - project key
- `name` - project name
- `slug` - project slug
- `repo-name` - repository name, from the `origin` remote URL (last path segment, without `.git`), or the working copy's folder name when there is no `origin`
- `repo-remote` - normalized `origin` URL (user info and scheme removed, host lowercased, trailing `/` and `.git` removed), or `null`
- `working-copies` - every checkout of the repository DevCraft has run in: `path`, `branch` (`null` on a detached HEAD or outside git), and `last-seen` (ISO 8601 UTC)
- `features` - array of features

Each feature entry has:

- `id` and `folder-name` - folder name {feature-guid}
- `feature-name` - feature name
- `slug` - feature slug
- `description` - feature short description
- `storage-type` - feature storage type
- `work-item-id` - the work item's ID in any tracker (free text such as `1234`, `PROJ-482`, `AB#1234`), or `null`
- `work-item-title` - the work item's own title, or `null`; Create Branch uses it for `{Title}`, falling back to the feature name
- `external-reference` - the work item's web URL (absolute `http` or `https`), or `null`
- `branch` - the git branch the feature is worked on, or `null`
- `status` - feature state

Files written by DevCraft beta 20 or earlier load unchanged: a `repo-location` value becomes the first working copy.

## Where Features Are Indexed

- `projects.json` indexes every feature of every storage type, and owns each feature's `status`.
- The repository `.devcraft/configure.json` `Features` list holds only `repo-central` features, so those travel with the repository. System Central, ADO, GitHub, and JIRA features are never committed to the repository. When no repo-central feature exists, `Features` is left out entirely.
- For a repo-central feature, both files are written: the repository owns the name, work item ID, URL, and branch; `projects.json` owns `status`.
- The repository `SelectedFeatureStorage` is the storage type given to new features. It does not move existing features.

When `devcraft -force` repairs a working copy, and when agents keep the index by hand, keep these rules:

1. Record the working copy (path, current branch, now) and refresh `repo-name` and `repo-remote`. Never remove another working copy.
2. Move any non-repo-central entry found in `configure.json` into `projects.json` (added when missing; the central record wins when it exists), then remove it from `configure.json` and ask the operator to commit the change.
3. Add missing repo-central entries to `projects.json` and carry the central `status` back.

The project key and each feature folder name are randomly generated GUID values. The same project key is stored in the repository `.devcraft/configure.json`, which is committed, so every clone and worktree of the repository maps to the same project entry.

If a clone has a project key that `projects.json` does not know, but its normalized `origin` matches a known project's `repo-remote`, ask the operator whether the clone should use that project's key. Yes rewrites only `ProjectKey` in that clone's `configure.json` (commit it); No keeps a separate project. Merging two projects that already exist is not supported.

## Concurrent Sessions

Several agents or `devcraft -force` runs may work on the index at the same time. Every change to `projects.json` is made while holding `features/projects.json.lock` and is written atomically (`projects.json.tmp`, then replaced). A session that cannot get the lock within about 2 seconds reports "projects.json is busy in another DevCraft session. Try again." and changes nothing. A leftover `.lock` file is harmless.

Agents that edit `projects.json` by hand do not take the lock: re-read the file right before editing and change only the value you mean to change (for example one feature's `status`).

## Start a Feature

1. Read the repository project key from `.devcraft/configure.json`.
2. Resolve that project key in the profile-level `features/projects.json`.
3. If the project is not listed, create a new project entry with a generated project key and write the same key to the repository configure file.
4. Create a feature entry under that project with a feature name, feature slug, short description, generated GUID folder name, and the optional work item ID, title and URL.
5. Create the feature artifact folder under profile-level `features/{feature-guid}`.
6. Store the standard DevCraft feature artifacts inside that GUID-named folder.

## Features in DevCraft 2.x

The 2.x CLI lists and acts on Features from the service: the Board (`devcraft feature list` prints its open cards), each card's menu (Open details, the state actions, Start a conversation about the feature, Open working copy, Commit Code, Switch and Pull, Create Branch, Merge From) and Work Items for creating work. It does not read or write `projects.json` for this. The feature artifacts described here are edited by agents directly, keeping the slug and GUID folder name stable so a feature can always be resolved by either.

## Working Copies

Working copies are repository records in the DevCraft service. `Repository Groups` → `Repositories` → `Remove Working Copy` removes the selected record after confirmation; the folder on disk is never deleted.

## Changing Feature Storage

The 2.x CLI has no storage selection. A repository's `SelectedFeatureStorage` stays as it is, and existing feature folders are left alone.

## Edit Feature Artifacts

When DevCraft edits a feature artifact in System Central mode, it must:

1. Read the project key from the repository DevCraft configure file.
2. Resolve the matching project from profile-level `features/projects.json`.
3. Resolve the feature by slug within that project.
4. Open the artifact from profile-level `features/{feature-guid}`.
5. Save the updated artifact back to the same central feature folder.
6. Keep `features/projects.json` current.

## State Rules

- The repository DevCraft folder may still contain project-local configuration.
- Feature documentation is owned by the profile DevCraft folder.
- The repository configure file stores the project key used to find the project in the profile-level index.
- The project index must stay accurate enough for DevCraft to find the correct repository, project, feature, and GUID feature folder on the next run.
