using DevCraft.Cli.Agents;

namespace DevCraft.Cli.Projects;

/// <summary>The agent runners the adapted project flows use (Beta 12 TASK-053 to TASK-055).</summary>
public sealed record ProjectAgentTools(InteractiveAgentLauncher Interactive, HeadlessAgentRunner Headless);
