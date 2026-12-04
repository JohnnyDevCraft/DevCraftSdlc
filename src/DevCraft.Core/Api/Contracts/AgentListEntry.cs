namespace DevCraft.Core.Api.Contracts;

/// <summary>One row of the agent lists: the agent and its links.</summary>
public sealed record AgentListEntry(AgentView Agent, AgentLinks? Links);
