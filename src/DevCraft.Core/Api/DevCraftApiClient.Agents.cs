using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<List<AgentListEntry>>> GetAgentsAsync(AgentListKind kind, CancellationToken cancellationToken = default) =>
        GetAsync<List<AgentListEntry>>(AgentsRoute(kind), cancellationToken);

    public Task<ApiResult<IdResponse>> CreateAgentAsync(AgentListKind kind, AgentRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<IdResponse>(HttpMethod.Post, AgentsRoute(kind), request, cancellationToken);

    public Task<ApiResult<IdResponse>> UpdateAgentAsync(AgentListKind kind, Guid id, AgentRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<IdResponse>(HttpMethod.Put, $"{AgentsRoute(kind)}/{id}", request, cancellationToken);

    public Task<ApiResult> DeleteAgentAsync(AgentListKind kind, Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Delete, $"{AgentsRoute(kind)}/{id}", null, cancellationToken);

    public Task<ApiResult<AgentScanResult>> ScanAgentSystemsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<AgentScanResult>(HttpMethod.Post, "/api/agent-systems/scan", null, cancellationToken);

    public async Task<ApiResult<AgentSystem>> GetAgentSystemAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var all = await GetAgentSystemsAsync(cancellationToken);
        if (!all.IsSuccess)
        {
            return all.As<AgentSystem>(null);
        }

        var system = all.Value?.FirstOrDefault(s => s.Id == id);
        return system is null
            ? new ApiResult<AgentSystem>(ApiResultKind.NotFound, "Agent system not found.", null, 404)
            : all.As(system);
    }

    public Task<ApiResult> UpdateAgentSystemAsync(Guid id, AgentSystemUpdateRequest request, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Put, $"/api/agent-systems/{id}", request, cancellationToken);

    public Task<ApiResult<IdResponse>> AddAgentSystemModelAsync(Guid systemId, AgentSystemValueRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<IdResponse>(HttpMethod.Post, $"/api/agent-systems/{systemId}/models", request, cancellationToken);

    public Task<ApiResult<IdResponse>> AddAgentSystemLevelAsync(Guid systemId, AgentSystemValueRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<IdResponse>(HttpMethod.Post, $"/api/agent-systems/{systemId}/levels", request, cancellationToken);

    private static string AgentsRoute(AgentListKind kind) => kind == AgentListKind.Review ? "/api/review-agents" : "/api/agents";
}
