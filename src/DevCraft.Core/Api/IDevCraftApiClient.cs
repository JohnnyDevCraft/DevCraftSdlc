using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

/// <summary>
/// The typed DevCraft API client the CLI uses (Beta 12 TASK-007). Every call takes a cancellation token and returns an
/// <see cref="ApiResult"/>; nothing throws for HTTP or transport problems. Each area adds its methods in its own
/// partial file.
/// </summary>
public partial interface IDevCraftApiClient
{
    /// <summary>Base URL and token file this client uses (the token itself is never exposed).</summary>
    DevCraftApiConnection Connection { get; }

    /// <summary>Called with a short message before calls that may wait for the service's tick gate.</summary>
    Action<string>? Waiting { get; set; }

    Task<ApiResult<HealthResponse>> GetHealthAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<AppConfig>> GetSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>The settings as raw JSON, so unknown and unshown keys survive a save.</summary>
    Task<ApiResult<JsonObject>> GetSettingsJsonAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<RepoGroup>>> GetRepoGroupsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<Repo>>> GetReposAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<Project>>> GetProjectsAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<List<AgentSystem>>> GetAgentSystemsAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens AI Assistance in a terminal from the service, as the UI's Assist button does.</summary>
    Task<ApiResult> LaunchAssistAsync(AssistLaunchRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<List<AgentRun>>> GetRunsAsync(bool openOnly = false, CancellationToken cancellationToken = default);

    Task<ApiResult<AgentRun>> GetRunAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a confirmable call with its endpoint's own confirm field (<see cref="ConfirmConventions"/>): unconfirmed
    /// first, then, if the operator agrees to the service's warning, confirmed.
    /// </summary>
    Task<ApiResult> SendConfirmedAsync(HttpMethod method, string path, JsonObject? body, Func<string, bool> askOperator,
        IReadOnlyList<Guid>? expectedFeatureIds = null, CancellationToken cancellationToken = default);
}
