# DevCraft Initialized Context

## Purpose

Use this file with `soul.md` and `DevCraft.md` when an agent works with DevCraft.

## DevCraft Mode

- Treat `soul.md` as the operator and assistant identity context.
- DevCraft 2.x keeps its data in the DevCraft service. Work Items, Features, Projects, repositories, agents, the library (skills, standards, architectures, governance, templates) and situational awareness are read and written through the Local DevCraft API, or the MCP tools that `devcraft mcp` provides.
- Treat the profile `configure.json` as the Version 1 catalog of skills, standards, architectures, templates and project types. It is read by `devcraft migrate` and Library > Import Existing Library; the 2.x CLI keeps its structure current at launch and rewrites it only when its content would change.
- Prefer referenced library items by name or slug when asking DevCraft to use reusable guidance.
- Keep DevCraft workflow state explicit and auditable.
- Do not create, modify, or overwrite project workflow files unless DevCraft's current feature state allows implementation.
- When a repository already contains `.devcraft`, operate in DevCraft mode rather than reinstalling DevCraft.

## Startup Handoff

When the DevCraft CLI launches an agent, it uses the agent system, model and thinking level chosen from Agents > Agent Systems, builds the prompt from the DevCraft service's data, and prints the command line before the launch.
