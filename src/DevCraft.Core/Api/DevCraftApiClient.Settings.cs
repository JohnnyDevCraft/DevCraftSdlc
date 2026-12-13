using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Logging;
using DevCraft.Core.Watchers;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<SettingsSaveResponse>> SaveSettingsAsync(JsonObject settings, CancellationToken cancellationToken = default) =>
        SendAsync<SettingsSaveResponse>(HttpMethod.Put, "/api/settings", settings, cancellationToken);

    public Task<ApiResult<JsonObject>> SetAutoMergeAsync(bool enabled, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Put, "/api/settings/auto-merge", new Contracts.AutoMergeSwitchRequest(enabled), cancellationToken);

    public Task<ApiResult<AnnounceStatusResponse>> GetAnnounceStatusAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AnnounceStatusResponse>("/api/announce/status", cancellationToken);

    public Task<ApiResult<AnnounceStatusResponse>> TestAnnouncementAsync(CancellationToken cancellationToken = default) =>
        SendAsync<AnnounceStatusResponse>(HttpMethod.Post, "/api/announce/test", null, cancellationToken);

    public Task<ApiResult<TerminalsResponse>> GetTerminalsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<TerminalsResponse>("/api/terminals", cancellationToken);

    public Task<ApiResult<DevCraft.Core.Launching.EditorListing>> GetEditorsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<DevCraft.Core.Launching.EditorListing>("/api/editors", cancellationToken);

    public Task<ApiResult<AgentScanResult>> RescanAgentSystemsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<AgentScanResult>(HttpMethod.Post, "/api/agent-systems/scan", null, cancellationToken);

    public Task<ApiResult<AgentInstructionsResponse>> GetAgentInstructionsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AgentInstructionsResponse>("/api/agent-instructions", cancellationToken);

    public Task<ApiResult<List<string>>> GetServiceLogDatesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<string>>("/api/service-log/dates", cancellationToken);

    public Task<ApiResult<ServiceLogPage>> GetServiceLogAsync(ServiceLogFilter filter, CancellationToken cancellationToken = default) =>
        GetAsync<ServiceLogPage>($"/api/service-log?{filter.ToQuery()}", cancellationToken);

    public Task<ApiResult<TrelloConnectResponse>> ConnectTrelloAsync(string? apiKey, CancellationToken cancellationToken = default) =>
        SendAsync<TrelloConnectResponse>(HttpMethod.Post, "/api/trello/connect", new TrelloConnectRequest(apiKey), cancellationToken);

    public Task<ApiResult<TrelloConnectionStatus>> GetTrelloConnectionAsync(CancellationToken cancellationToken = default) =>
        GetAsync<TrelloConnectionStatus>("/api/trello/connection", cancellationToken);

    public Task<ApiResult<List<TrelloBoard>>> GetTrelloBoardsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<TrelloBoard>>("/api/trello/boards", cancellationToken);

    public Task<ApiResult<List<TrelloList>>> GetTrelloListsAsync(string boardId, CancellationToken cancellationToken = default) =>
        GetAsync<List<TrelloList>>($"/api/trello/boards/{Uri.EscapeDataString(boardId)}/lists", cancellationToken);

    public Task<ApiResult<List<TrelloWatcherView>>> GetTrelloWatchersAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<TrelloWatcherView>>("/api/watchers/trello", cancellationToken);

    public Task<ApiResult<TrelloWatcherView>> CreateTrelloWatcherAsync(TrelloWatcherRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<TrelloWatcherView>(HttpMethod.Post, "/api/watchers/trello", request, cancellationToken);

    public Task<ApiResult> DeleteTrelloWatcherAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Delete, $"/api/watchers/trello/{id}", null, cancellationToken);

    public Task<ApiResult<List<TrelloWatcherView>>> PollTrelloWatchersAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<TrelloWatcherView>>(HttpMethod.Post, "/api/watchers/trello/poll", null, cancellationToken);
}
