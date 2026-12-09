# AGENT.md

## Project Guidance

This repository uses DevCraft mode.

Shared cross-project guidance lives in `/Users/john/codex-setup` and remains the source of truth for reusable rules until this repository intentionally replaces that role.

Before meaningful project work:

1. Read `/Users/john/codex-setup/AGENT.md`.
2. Read `/Users/john/codex-setup/MODES.md`.
3. Read `/Users/john/codex-setup/modes/DevCraft.md`.
4. Read the relevant standards, architecture, tool, and design files from `/Users/john/codex-setup`.
5. Read this repository's DevCraft control files under `.devcraft/`.

## Active Mode

- Mode: `DevCraft`
- Project Status: `Discovery`
- Discovery Stage: `Brainstorming`
- Control Folder: `.devcraft/`

## Current Architecture (2.x)

DevCraft 2.x is service-centred. The DevCraft service (`src/DevCraft.Service`) owns the database, the Local DevCraft API
and the automation loop; shared logic and the API client live in `src/DevCraft.Core`. The desktop app
(`src/DevCraft.UI`) and the `devcraft` CLI (`src/DevCraft.Cli`) are clients of the API.
The CLI requires the DevCraft service: its main menu (Board, Work Items, Projects, Repository Groups, Agents, Library, Situational Awareness, DevCraft
Settings) reads and writes only through the API, resolves its scope from the launch folder, and creates no `.devcraft`
folder or profile data files. `devcraft migrate` is the only command that writes the database directly; stop the service
before running it. `docs/parity-inventory.md` maps every UI control and API call to its CLI equivalent and test.

## Hard Gates

- Do not write application code unless an active DevCraft feature is in `Implementation`.
- Do not move project discovery stages, feature states, or implementation phases unless the operator explicitly asks.
- New material work starts with DevCraft discovery or a feature spec before implementation.
- Every hand-authored C# type must live in its own file once implementation begins.
- Automated tests must stay focused on one use case or business outcome per test.

## Bumping the product version

Edit `<Version>` in `Directory.Build.props` (`X.Y.Z` or `X.Y.Z-prerelease`). Nothing else holds the product version: the desktop app's version module, its packaging metadata, the installer names and the release tag are all derived from it at build time.

- Never edit a version in `src/DevCraft.UI/package.json`, `package-lock.json` or any generated file
  (`src/DevCraft.UI/src/app/version.generated.ts`).
- Do not add tests that assert the current product version or compare one version declaration with another.

## Current Project Direction

DevCraft is being developed as a full replacement for SpecKit and as a standalone repository that can manage documentation-first software delivery.

Initial product direction includes:

- refining the DevCraft rules currently living in `/Users/john/codex-setup`
- creating a reusable repository structure for DevCraft itself
- building .NET console applications to manage and run DevCraft workflows
- using Spectre.Console for polished console interfaces
- adding an ASCII-art capability for console banners or generated text

