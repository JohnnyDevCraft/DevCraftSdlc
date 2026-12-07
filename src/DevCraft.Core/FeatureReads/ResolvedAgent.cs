using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>Whose skills and governance a read uses: the run's agent or review agent, else the selected step agent.</summary>
internal sealed record ResolvedAgent(AgentRun? Run, Guid? AgentId, Guid? ReviewAgentId);
