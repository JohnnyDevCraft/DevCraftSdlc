using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Logging;
using DevCraft.Core.Watchers;

namespace DevCraft.Core.Api;

/// <summary>DevCraft Settings: config save, terminals, agent rescan, instructions, service log and Trello (Beta 12 TASK-087).</summary>
public partial interface IDevCraftApiClient
{
    /// <summary>Replaces the whole config; send the object read from <see cref="GetSettingsJsonAsync"/> so nothing is lost.</summary>
    Task<ApiResult<SettingsSaveResponse>> SaveSettingsAsync(JsonObject settings, CancellationToken cancellationToken = default);

    /// <summary>Turns the automatic merge master switch on or off; the general save never does (WI-145 R2).</summary>
    Task<ApiResult<JsonObject>> SetAutoMergeAsync(bool enabled, CancellationToken cancellationToken = default);

    /// <summary>DevCraft Announce status (<c>GET /api/announce/status</c>, WI-140 R9.2).</summary>
    Task<ApiResult<AnnounceStatusResponse>> GetAnnounceStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Queues the Test Announcement (<c>POST /api/announce/test</c>): 202, or a conflict when speech is unavailable.</summary>
    Task<ApiResult<AnnounceStatusResponse>> TestAnnouncementAsync(CancellationToken cancellationToken = default);

    /// <summary>The terminals on this platform; the service discovers them on every call, so this is also the rescan.</summary>
    Task<ApiResult<TerminalsResponse>> GetTerminalsAsync(CancellationToken cancellationToken = default);

    /// <summary>The VS Code installs (<c>GET /api/editors</c>); discovered on every call, so this is also the rescan.</summary>
    Task<ApiResult<DevCraft.Core.Launching.EditorListing>> GetEditorsAsync(CancellationToken cancellationToken = default);

    /// <summary>Finds installed agent CLIs again (<c>POST /api/agent-systems/scan</c>).</summary>
    Task<ApiResult<AgentScanResult>> RescanAgentSystemsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<AgentInstructionsResponse>> GetAgentInstructionsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<string>>> GetServiceLogDatesAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<ServiceLogPage>> GetServiceLogAsync(ServiceLogFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Starts the Trello sign-in. A null key reuses the saved one.</summary>
    Task<ApiResult<TrelloConnectResponse>> ConnectTrelloAsync(string? apiKey, CancellationToken cancellationToken = default);

    Task<ApiResult<TrelloConnectionStatus>> GetTrelloConnectionAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<TrelloBoard>>> GetTrelloBoardsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<TrelloList>>> GetTrelloListsAsync(string boardId, CancellationToken cancellationToken = default);

    Task<ApiResult<List<TrelloWatcherView>>> GetTrelloWatchersAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<TrelloWatcherView>> CreateTrelloWatcherAsync(TrelloWatcherRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult> DeleteTrelloWatcherAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Polls every watcher now and returns the refreshed list.</summary>
    Task<ApiResult<List<TrelloWatcherView>>> PollTrelloWatchersAsync(CancellationToken cancellationToken = default);
}
