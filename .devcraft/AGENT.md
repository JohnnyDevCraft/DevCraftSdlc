# AGENT.md

## Project Context

- Active Mode: `DevCraft`
- DevCraft Control Folder: `.devcraft/`
- Project Name: DevCraft
- Primary Goal: Build DevCraft into a full SpecKit replacement and standalone repository for documentation-first software delivery.
- Project Status: Discovery
- Valid Project Statuses: Discovery | Active | Maintenance
- Branching Model: Undecided
- Master Branch: Undecided

## Languages and Frameworks

- Languages: C# planned for console tooling
- Frameworks: .NET planned for console applications

## Architecture

- Selected Architecture: Undecided during discovery
- Notes: Early direction favors a .NET console tooling suite with a documentation/workflow core. Architecture decisions remain in discovery.

## Tools

- Relevant Tools: Spectre.Console planned; ASCII-art generation library or approach pending research
- Notes: Console UI tooling is a first-class project need, but implementation is gated behind DevCraft feature approval.

## Work Management

- Work Item Store: DevCraft artifacts under `.devcraft/`
- Work Item Tooling: DevCraft itself

## Collaboration

- Number of Contributors: Initially one operator with AI assistance
- Shared Repository Purpose: Reusable DevCraft project rules, workflow templates, and console tools

## Project Setup Notes

- Who Will Use It: John and future projects that need a structured AI-assisted specification workflow
- Why It Is Needed: The existing DevCraft rules live inside shared Codex setup and need to become a capable standalone system.
- Ubiquitous Language Notes: DevCraft, operator, project discovery, feature state, implementation phase, control files
- Governing Rules: DevCraft mode controls project discovery, feature design, implementation gating, and results tracking.
- Security Concerns: Avoid automating destructive repository or workflow changes without explicit operator approval.

## Current Priorities

- Priority 1: Define DevCraft as a SpecKit replacement.
- Priority 2: Establish the repository control structure and discovery record.
- Priority 3: Specify console tooling before implementing it.

## Discovery Tracking

- Discovery Stage: Brainstorming
- Valid Discovery Stages: Brainstorming | Architecture Planning | Model Design | Brand and Theming | Governance Design | Complete
- MVP Definition Status: In progress

## Active Feature Tracking

- Active Feature ID: 04823711-b034-44fd-996a-4b0c3bbd9555
- Active Feature Name: Beta 12 — CLI/UI Functional Parity and Unified Situational Awareness (Feature; WI-125; Implementation; system-central; branch JohnnyDevCraft/feature/WI-125-beta12-cli-ui-parity-unified-situational; the CLI becomes a full client of the DevCraft service in nine packages, plus unified, API-only situational awareness; Packages 1-9 implemented and green 2026-12-04; version 2.0.0-beta.12; waiting on operator: Project record refresh (TASK-099), PR review and merge, then tag v2.0.0-beta.12 and the release run)
- Open Feature: b0570914-2bc9-4b62-9e82-717989f38151 Version 2 (Feature; Implementation since 2026-12-01, Agent Operator Mode; system-central)
- Open Feature: 7e8ae8db-1395-4567-b42a-e9ead0cacef0 BUG - Service not starting on this Mac after install. (Bug; Implementation since 2026-12-04, User Operator Mode, operator authorized all phases together and a PR; system-central; branch JohnnyDevCraft/bug/beta10-schema-upgrade-crash-loop; root cause: v4->v5 data step `MovePlanProjects` queries `WorkItems.LastErrorAt`, added in v7, so beta.10 crash-loops on databases at schema version 4 or older; operator's Mac fixed by hand (CL-001, backup `~/.DevCraft/data/devcraft.db.bak-20261204-pre-beta10-fix`); CL-001..004 resolved: data steps and version bump in one transaction, log and exit non-zero, standalone hotfix 2.0.0-beta.11; Research done (CL-005: CLI migrate included); tasks.md: Phases 0-4 + final validation; Analysis ANALYSIS-001..004 resolved (004 risk accepted); Phases 0-4 implemented and green 2026-12-04 (Core 625, Service 140, Cli 526), VAL-003 harness passed on the real v4 backup copy; version 2.0.0-beta.11; merged to master (d4a7e17) but never tagged, so it first ships in 2.0.0-beta.12)
- Open Feature: ced0374a-671d-4c76-9852-cb7d499df936 V2.0.0-Beta6 - Improvements and Bug Fixes (Feature; Implementation since 2026-12-02, User Operator Mode, operator authorized all phases together; system-central; branch JohnnyDevCraft/feature/v2-0-0-beta6-improvements; Clarification CL-001..021, Analysis ANALYSIS-001..012 resolved; includes AI Assistance wizard and Default Terminal selector; Phases 1-7 implemented and green 2026-12-02 (Core 433, Service 79, Cli 525, UI 93), release notes drafted; waiting on operator: commit/push for the CI matrix, Mac checks and R10 confirmation, manual terminal/assist/summarize launches, installed-service validation; uncommitted)
- Last Completed Feature: 475ff0f1-0b23-4241-bf8f-1a1074646a5c Automated Feature Creation Failing (Bug; Complete 2026-12-01, User Operator Mode; released as 2.0.0-beta.5; ISSUE-001 AD0001 analyzer warning and ISSUE-002 interactive UI validation deferred)
- Previously Completed Feature: 94f92d96-6052-4614-9277-8a3f4cef0ded Live Branch in the Header (Feature; Complete 2026-11-03, Agent Operator Mode; released as 1.0.0-beta.26)
- Previously Completed Feature: dee30f64-1898-4ab7-90b9-80ac2513df95 Protect the Profile Folder from Being Treated as a Project (Bug; Complete 2026-10-16; released as 1.0.0-beta.23; the beta.22 tag failed Linux CI and has no release)
- Previously Completed Feature: 84ebd2e2-0e66-4100-adcf-fb4fc577fe55 Feature Repo Linking - Advanced (Complete 2026-10-16, Agent Operator Mode; released as 1.0.0-beta.21)
- Open Feature: ce090732-f01f-4810-be42-1a79d54fbeed GIT Management Feature (Implementation; committed and released as 1.0.0-beta.20 in 61dc237)
- Previously Completed Feature: 5aade414-d9f5-41ee-9425-21a41c35d52d Feature Listing & SpecKit Import & New Feature Form (Complete 2026-10-14; released as 1.0.0-beta.19, completed in Agent Operator Mode)
- Open Feature: 1976e2e8-7abe-4726-a69b-5d1e15daf2d8 Issues running on Windows (Implementation; Phases 1 and 2 done and pushed, Windows CI green; awaiting the operator's Windows test, which unblocks Phase 3)

## Working Agreements

- DevCraft control files live under `.devcraft/`.
- New projects begin in project status `Discovery`.
- Project discovery begins in discovery stage `Brainstorming`.
- Every DevCraft feature starts with `spec.md`.
- Features may only move to the next state when the operator explicitly asks.
- Features may only move to the next implementation phase when the operator explicitly asks.
- Code is only allowed while the active feature state is `Implementation`.
- Implementation must follow TDD: red test, green implementation, refactor while tests stay green.
- DevCraft installation creates and maintains `.devcraft/` artifacts only; preserve root `AGENT.md` and `AGENTS.md` if they already exist.
- Context files must be updated as part of completed work.
- CLI inputs that edit an existing value or offer a default use a pre-filled Terminal.Gui form (`EditValue` / `EditFields` / `EditText`) that can be saved as-is or changed. Spectre `Ask` is only for inputs with no existing or default value, except the new feature name, which uses the `EditValue` form so the cursor can move. (Operator directives, 2026-10-14, features eb957661-e935-4694-8077-1beda3154834 and 5aade414-d9f5-41ee-9425-21a41c35d52d.)
- Feature `status` in profile `features/projects.json` is authoritative and is carried into the repository `.devcraft/configure.json`. Update the central status when a feature's state changes. (Operator directive, 2026-10-14.)
