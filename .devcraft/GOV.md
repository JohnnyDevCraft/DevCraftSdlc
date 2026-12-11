# Governance

## Purpose

Track the rules, controls, approvals, and operational boundaries that govern DevCraft.

## Product Governance

- Who can use the system: John initially; future developers and AI agents after the repository matures
- Who can administer the system: The operator
- Approval requirements: The operator controls project discovery movement, feature state movement, and implementation phase movement
- Business rules: DevCraft must preserve documentation-first workflow control

## Security Governance

- Sensitive data concerns: DevCraft project files may contain project-specific context and should avoid unnecessary secrets. Situational awareness data includes personal contact details (names, emails, phones, relationships) stored in the profile folder or MongoDB.
- Secret handling: `.env` and `.env.*` files are git-ignored (except `.env.example`). The MongoDB connection string is stored in the profile `configure.json`, not in the repository.
- Authentication requirements: None in DevCraft itself; external AI clients and GitHub use their own authentication
- Authorization requirements: Repository and workflow mutation must follow operator approval
- Audit and logging expectations: Feature implementation must record results in `results.md`
- Integrity checks: The imported SpecKit constitution is tracked by MD5 hash in `.devcraft/README.md`

## AI Governance

- What AI may do directly: Maintain DevCraft control files during authorized discovery and planning
- What AI may draft only: Specs, research, tasks, analysis, and implementation plans before approval
- What requires human approval: State transitions, implementation start, implementation phase movement, and rule changes
- What must never be automated: Bypassing DevCraft gates or silently changing feature/project status
- Personalization data: Soul file content is operator-provided identity and working-context guidance for the AI. It exists to tell the AI who it is and who it is working for.
- Headless agent runs: Folder scans, repository upgrades, summary compression, SpecKit import, and Infer Project Details run the default agent non-interactively and return structured JSON. DevCraft writes the files from that response. Upgrade prompts tell the agent to read files before changing them, preserve user-authored content, and not delete feature folders until their content is preserved.
- Status tracking: Setting a feature status records the actual DevCraft state only and does not authorize implementation. Conversations must not manufacture projects, features, work item IDs, or status changes.

## Engineering Governance

- Branching model: `master` is the main branch; CI runs on pushes to `master` and on pull requests. No further branching policy is defined.
- Release or deployment controls: Releases are published from `v*.*.*` Git tags. The release workflow runs tests, publishes self-contained single-file binaries for `osx-arm64`, `osx-x64`, `linux-x64`, and `win-x64`, packages each with the `profile` folder and installer, and attaches them to a GitHub Release. Every tagged release, pre-release versions included, is published as a full release marked Latest. The version is set in `Directory.Build.props`.
- Testing requirements: One responsibility per automated test; validation must prove the user-visible outcome. `dotnet test --configuration Release` must pass on Ubuntu and Windows in CI. Installer tests run on Windows PowerShell 5.1 and PowerShell 7. A live Windows install check runs but is informational and does not fail CI.
- Code structure rules: Every hand-authored C# type lives in its own file. Nullable reference types are enabled. External processes and console I/O sit behind interfaces so tests use fakes.
- Documentation requirements: DevCraft artifacts are part of the product and must stay current
- Installation requirements: Install scripts must be explicit, reviewable, and limited to copying required DevCraft binaries, Markdown structure files, and approved plugin/extension assets into the user's profile `.DevCraft` folder unless the operator approves additional behavior. Reinstalls must preserve `soul.md`, `configure.json`, and `features/projects.json`. PATH changes can be skipped with `DEVCRAFT_NO_MODIFY_PATH`.
- Repository installation rules: `DevCraftInstaller` creates missing `.devcraft/` control files only and never overwrites existing ones.
- Plugin governance: Plugins and related extensions loaded from the profile `.DevCraft` folder need a later trust and permission model before execution behavior is implemented.
- Soul governance: Keep the soul-file workflow simple. The operator authors the soul file, and DevCraft uses it as local AI identity and operator-context guidance.
- Editing rules: Edits and defaults use pre-filled Terminal.Gui forms so the operator changes existing values instead of retyping them.

## Operational Governance

- Queue or background process requirements: None identified yet
- Failure handling rules: Console tooling and install scripts should surface failures clearly and avoid destructive defaults
- Support or escalation notes: Unresolved workflow decisions return to the operator

## Notes

This repository is intentionally being built with DevCraft itself. That means the console application may not be created until a feature reaches `Implementation`.
