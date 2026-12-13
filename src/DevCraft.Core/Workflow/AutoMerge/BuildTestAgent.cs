using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>Who runs Build &amp; Test: a configured agent, or the built-in agent settings when <paramref name="Agent"/> is null (WI-145 R32).</summary>
public sealed record BuildTestAgent(Agent? Agent, AgentSystem System, string Model, string? ThinkingLevel);
