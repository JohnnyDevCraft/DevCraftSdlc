using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<BoardResponse>> GetBoardAsync(bool includeClosed = false, CancellationToken cancellationToken = default) =>
        GetAsync<BoardResponse>(includeClosed ? "/api/board?includeClosed=true" : "/api/board", cancellationToken);

    public Task<ApiResult<FeatureDetailResponse>> GetFeatureAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<FeatureDetailResponse>($"/api/features/{id}", cancellationToken);

    public Task<ApiResult<FeatureManifest>> GetFeatureContextAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<FeatureManifest>($"/api/features/{id}/context", cancellationToken);

    public Task<ApiResult<LogResolutionState>> ResolveFeatureLogAsync(Guid id, Guid logId, string note, CancellationToken cancellationToken = default) =>
        SendAsync<LogResolutionState>(HttpMethod.Post, $"/api/features/{id}/logs/{logId}/resolve", new ResolveLogRequest(note), cancellationToken);

    public Task<ApiResult<LogResolutionState>> ReopenFeatureLogAsync(Guid id, Guid logId, CancellationToken cancellationToken = default) =>
        SendAsync<LogResolutionState>(HttpMethod.Post, $"/api/features/{id}/logs/{logId}/reopen", new ReopenLogRequest(), cancellationToken);

    public Task<ApiResult> SaveFeatureDocAsync(Guid id, FileType type, string contents, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Put, $"/api/features/{id}/docs/{type}", new ContentsRequest(contents), cancellationToken);

    public Task<ApiResult> AddFeatureLogAsync(Guid id, string comment, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/features/{id}/log", new CommentRequest(comment), cancellationToken);

    public async Task<ApiResult<FeatureImageUpload>> UploadFeatureImageAsync(Guid id, string filePath, CancellationToken cancellationToken = default)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing was sent: an unreadable file is the operator's input, not a service failure.
            return new ApiResult<FeatureImageUpload>(ApiResultKind.BadInput, $"Could not read {filePath}: {exception.Message}", null);
        }

        ByteArrayContent file = new(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(ImageMediaType(filePath));
        MultipartFormDataContent form = new() { { file, "file", Path.GetFileName(filePath) } };
        return await SendAsync<FeatureImageUpload>(HttpMethod.Post, $"/api/features/{id}/images", form, cancellationToken);
    }

    public Task<ApiResult<string>> ExportFeatureAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<string>($"/api/features/{id}/export", cancellationToken);

    public Task<ApiResult> RunFeatureAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/features/{id}/run", null, cancellationToken);

    public Task<ApiResult> UnblockFeatureAsync(Guid id, string? comment, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/features/{id}/unblock", new CommentRequest(comment), cancellationToken);

    public Task<ApiResult> ReturnFeatureAsync(Guid id, string comment, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/features/{id}/return", new CommentRequest(comment), cancellationToken);

    public async Task<ApiResult<MergeLocallyResponse>> MergeLocallyAsync(Guid id, MergeLocallyRequest request, CancellationToken cancellationToken = default)
    {
        Waiting?.Invoke("Waiting for the DevCraft service...");
        return WithMergeBody(await SendRawAsync(HttpMethod.Post, $"/api/features/{id}/merge-locally", request, cancellationToken));
    }

    public async Task<ApiResult<MergeLocallyResponse>> RecheckLocalMergeAsync(Guid id, CancellationToken cancellationToken = default) =>
        WithMergeBody(await SendRawAsync(HttpMethod.Post, $"/api/features/{id}/merge-locally/recheck", new JsonObject(), cancellationToken));

    private static ApiResult<MergeLocallyResponse> WithMergeBody(ApiResult result)
    {
        MergeLocallyResponse? body = null;
        try
        {
            body = string.IsNullOrWhiteSpace(result.Body) ? null : System.Text.Json.JsonSerializer.Deserialize<MergeLocallyResponse>(result.Body, Json);
        }
        catch (System.Text.Json.JsonException)
        {
            // Not a Merge Locally answer (an older service or a proxy error page): the result's message still says what happened.
        }

        return result.As(body);
    }

    public Task<ApiResult> CompleteFeatureAsync(Guid id, Func<string, bool> askOperator, CancellationToken cancellationToken = default)
    {
        Waiting?.Invoke("Waiting for the DevCraft service...");
        return SendConfirmedAsync(HttpMethod.Post, $"/api/features/{id}/complete", new JsonObject(), askOperator, cancellationToken: cancellationToken);
    }

    public Task<ApiResult> MoveFeatureAsync(Guid id, FeatureStatus target, Func<string, bool> askOperator, CancellationToken cancellationToken = default)
    {
        Waiting?.Invoke("Waiting for the DevCraft service...");
        return SendConfirmedAsync(HttpMethod.Post, $"/api/features/{id}/move", new JsonObject { ["target"] = target.ToString() }, askOperator,
            cancellationToken: cancellationToken);
    }

    public async Task<ApiResult> CancelFeatureAsync(Guid id, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonObject>(HttpMethod.Post, $"/api/features/{id}/cancel", null, cancellationToken);

    public async Task<ApiResult> ReleaseCopyAsync(Guid id, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonObject>(HttpMethod.Post, $"/api/features/{id}/release-copy", null, cancellationToken);

    public async Task<ApiResult> MakeSafeReleaseAsync(Guid id, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonObject>(HttpMethod.Post, $"/api/features/{id}/make-safe-release", null, cancellationToken);

    private static string ImageMediaType(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => "application/octet-stream",
    };
}
