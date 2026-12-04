using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<List<WorkItemSummary>>> GetWorkItemsAsync(Guid? projectId = null, CancellationToken cancellationToken = default) =>
        GetAsync<List<WorkItemSummary>>(projectId is { } id ? $"/api/workitems?projectId={id}" : "/api/workitems", cancellationToken);

    public Task<ApiResult<WorkItemDetail>> GetWorkItemAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<WorkItemDetail>($"/api/workitems/{id}", cancellationToken);

    public Task<ApiResult<WorkItemSummary>> CreateWorkItemAsync(WorkItemRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<WorkItemSummary>(HttpMethod.Post, "/api/workitems", request with { ConfirmProjects = false }, cancellationToken);

    public Task<ApiResult<WorkItemSummary>> UpdateWorkItemAsync(Guid id, WorkItemRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<WorkItemSummary>(HttpMethod.Put, $"/api/workitems/{id}", request with { Projects = null, ConfirmProjects = false }, cancellationToken);

    public Task<ApiResult> AddWorkItemProjectAsync(Guid id, Guid projectId, bool writes, Func<string, bool> askOperator, CancellationToken cancellationToken = default) =>
        SendConfirmedAsync(HttpMethod.Post, $"/api/workitems/{id}/projects", new JsonObject { ["projectId"] = projectId, ["writes"] = writes }, askOperator,
            cancellationToken: cancellationToken);

    public Task<ApiResult> SetWorkItemProjectWritesAsync(Guid id, Guid projectId, bool writes, Func<string, bool> askOperator, CancellationToken cancellationToken = default) =>
        SendConfirmedAsync(HttpMethod.Put, $"/api/workitems/{id}/projects/{projectId}", new JsonObject { ["writes"] = writes }, askOperator,
            cancellationToken: cancellationToken);

    public Task<ApiResult> RemoveWorkItemProjectAsync(Guid id, Guid projectId, Func<string, bool> askOperator, CancellationToken cancellationToken = default) =>
        SendConfirmedAsync(HttpMethod.Delete, $"/api/workitems/{id}/projects/{projectId}", null, askOperator, cancellationToken: cancellationToken);

    public Task<ApiResult> MarkWorkItemReadyAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/workitems/{id}/ready", null, cancellationToken);

    public async Task<ApiResult> CancelWorkItemAsync(Guid id, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonNode>(HttpMethod.Post, $"/api/workitems/{id}/cancel", null, cancellationToken);

    public async Task<ApiResult> ImportWorkItemFromTrackerAsync(Guid id, string reference, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonNode>(HttpMethod.Post, $"/api/workitems/{id}/import", new WorkItemImportRequest(reference), cancellationToken);

    public async Task<ApiResult> StartWorkItemInitInteractiveAsync(Guid id, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonNode>(HttpMethod.Post, $"/api/workitems/{id}/init-interactive", null, cancellationToken);

    public Task<ApiResult> RerunWorkItemInitAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/workitems/{id}/rerun-init", null, cancellationToken);

    // The raw string goes back untouched: re-formatting a DateTime could change the sub-second digits the service compares.
    public Task<ApiResult> DismissWorkItemErrorAsync(Guid id, string? errorAt, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, $"/api/workitems/{id}/dismiss-error", new JsonObject { ["errorAt"] = errorAt }, cancellationToken);

    public Task<ApiResult<WorkItemImportUrlResult>> ImportWorkItemFromUrlAsync(ImportUrlRequest request, CancellationToken cancellationToken = default) =>
        GatedAsync<WorkItemImportUrlResult>(HttpMethod.Post, "/api/workitems/import-url", request, cancellationToken);

    public async Task<ApiResult> ReleaseFeatureCopyAsync(Guid featureId, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonNode>(HttpMethod.Post, $"/api/features/{featureId}/release-copy", null, cancellationToken);

    public async Task<ApiResult> MakeSafeReleaseFeatureCopyAsync(Guid featureId, CancellationToken cancellationToken = default) =>
        await GatedAsync<JsonNode>(HttpMethod.Post, $"/api/features/{featureId}/make-safe-release", null, cancellationToken);
}
