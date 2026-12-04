using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

/// <summary>Agents, review agents and agent systems (Beta 12 TASK-057).</summary>
public partial interface IDevCraftApiClient
{
    Task<ApiResult<List<AgentListEntry>>> GetAgentsAsync(AgentListKind kind, CancellationToken cancellationToken = default);

    Task<ApiResult<IdResponse>> CreateAgentAsync(AgentListKind kind, AgentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<IdResponse>> UpdateAgentAsync(AgentListKind kind, Guid id, AgentRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult> DeleteAgentAsync(AgentListKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Scans this machine for agent systems again (<c>POST /api/agent-systems/scan</c>).</summary>
    Task<ApiResult<AgentScanResult>> ScanAgentSystemsAsync(CancellationToken cancellationToken = default);

    /// <summary>One agent system from the list (the service has no single-system GET).</summary>
    Task<ApiResult<AgentSystem>> GetAgentSystemAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> UpdateAgentSystemAsync(Guid id, AgentSystemUpdateRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<IdResponse>> AddAgentSystemModelAsync(Guid systemId, AgentSystemValueRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<IdResponse>> AddAgentSystemLevelAsync(Guid systemId, AgentSystemValueRequest request, CancellationToken cancellationToken = default);
}
