using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

/// <summary>The HTTP implementation of <see cref="IDevCraftApiClient"/> over a <see cref="DevCraftApiConnection"/>.</summary>
public sealed partial class DevCraftApiClient(DevCraftApiConnection connection) : IDevCraftApiClient
{
    /// <summary>The service's JSON: camelCase, enums as strings, cycles ignored.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
    };

    public DevCraftApiConnection Connection => connection;

    public Action<string>? Waiting { get; set; }

    /// <summary>Health never waits for the tick gate, so it gets the short probe timeout: a hung service fails fast.</summary>
    public Task<ApiResult<HealthResponse>> GetHealthAsync(CancellationToken cancellationToken = default) =>
        SendAsync<HealthResponse>(HttpMethod.Get, "/api/health", null, cancellationToken, authorize: false, timeout: connection.ProbeTimeout);

    public Task<ApiResult<AppConfig>> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AppConfig>("/api/settings", cancellationToken);

    public Task<ApiResult<JsonObject>> GetSettingsJsonAsync(CancellationToken cancellationToken = default) =>
        GetAsync<JsonObject>("/api/settings", cancellationToken);

    public Task<ApiResult<List<RepoGroup>>> GetRepoGroupsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<RepoGroup>>("/api/repo-groups", cancellationToken);

    public Task<ApiResult<List<Repo>>> GetReposAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<Repo>>("/api/repos", cancellationToken);

    public Task<ApiResult<List<Project>>> GetProjectsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<Project>>("/api/projects", cancellationToken);

    public Task<ApiResult<List<AgentSystem>>> GetAgentSystemsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<AgentSystem>>("/api/agent-systems", cancellationToken);

    public Task<ApiResult> LaunchAssistAsync(AssistLaunchRequest request, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, "/api/assist/launch", request, cancellationToken);

    public Task<ApiResult<List<AgentRun>>> GetRunsAsync(bool openOnly = false, CancellationToken cancellationToken = default) =>
        GetAsync<List<AgentRun>>(openOnly ? "/api/runs?open=true" : "/api/runs", cancellationToken);

    public Task<ApiResult<AgentRun>> GetRunAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<AgentRun>($"/api/runs/{id}", cancellationToken);

    public Task<ApiResult> SendConfirmedAsync(HttpMethod method, string path, JsonObject? body, Func<string, bool> askOperator,
        IReadOnlyList<Guid>? expectedFeatureIds = null, CancellationToken cancellationToken = default)
    {
        if (ConfirmConventions.For(method, path) is not { } field)
        {
            return SendRawAsync(method, path, body, cancellationToken);
        }

        return ConfirmConventions.SendWithConfirmation(
            confirmed => SendRawAsync(method, ConfirmConventions.Path(field, path, confirmed),
                ConfirmConventions.Body(field, body, confirmed, expectedFeatureIds), cancellationToken),
            askOperator);
    }

    private Task<ApiResult<T>> GetAsync<T>(string path, CancellationToken cancellationToken) =>
        SendAsync<T>(HttpMethod.Get, path, null, cancellationToken);

    /// <summary>Tells the operator the call may wait for the service's tick gate, then sends it.</summary>
    private Task<ApiResult<T>> GatedAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        Waiting?.Invoke("Waiting for the DevCraft service...");
        return SendAsync<T>(method, path, body, cancellationToken);
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken, bool authorize = true, TimeSpan? timeout = null)
    {
        var result = await SendRawAsync(method, path, body, cancellationToken, authorize, timeout);
        if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.Body))
        {
            return result.As<T>(default);
        }

        if (typeof(T) == typeof(string))
        {
            return result.As((T)(object)result.Body);
        }

        try
        {
            return result.As(JsonSerializer.Deserialize<T>(result.Body, Json));
        }
        catch (JsonException exception)
        {
            return new ApiResult<T>(ApiResultKind.Refused, $"The service answered {method} {path} with unexpected JSON: {exception.Message}", default, result.StatusCode, result.Body);
        }
    }

    private async Task<ApiResult> SendRawAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken, bool authorize = true, TimeSpan? timeout = null)
    {
        HttpContent? content = body switch
        {
            null => null,
            HttpContent http => http,
            JsonNode node => new StringContent(node.ToJsonString(Json), Encoding.UTF8, "application/json"),
            _ => new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json"),
        };
        var response = await connection.SendAsync(method, path, content, authorize, cancellationToken, timeout);
        return ApiResultMapper.Map(response, method);
    }
}
