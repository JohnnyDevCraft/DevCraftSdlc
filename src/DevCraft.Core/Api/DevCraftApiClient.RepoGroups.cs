using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<RepoGroup>> GetRepoGroupAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<RepoGroup>($"/api/repo-groups/{id}", cancellationToken);

    public Task<ApiResult<JsonObject>> CreateRepoGroupAsync(RepoGroup group, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Post, "/api/repo-groups", GroupBody(group), cancellationToken);

    public Task<ApiResult<RepoGroup>> UpdateRepoGroupAsync(RepoGroup group, CancellationToken cancellationToken = default) =>
        SendAsync<RepoGroup>(HttpMethod.Put, $"/api/repo-groups/{group.Id}", GroupBody(group), cancellationToken);

    public Task<ApiResult<JsonObject>> DeleteRepoGroupAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Delete, $"/api/repo-groups/{id}", null, cancellationToken);

    public Task<ApiResult<JsonObject>> RescanRepoGroupAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Post, $"/api/repo-groups/{id}/rescan", null, cancellationToken);

    public Task<ApiResult<RepoGroup>> LockRepoGroupAsync(Guid id, string? note, CancellationToken cancellationToken = default) =>
        SendAsync<RepoGroup>(HttpMethod.Post, $"/api/repo-groups/{id}/lock", new RepoGroupLockRequest(note), cancellationToken);

    public Task<ApiResult<RepoGroup>> UnlockRepoGroupAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<RepoGroup>(HttpMethod.Post, $"/api/repo-groups/{id}/unlock", null, cancellationToken);

    public Task<ApiResult<LaunchResponse>> LaunchAsync(LaunchRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<LaunchResponse>(HttpMethod.Post, "/api/launch", request, cancellationToken);

    public Task<ApiResult<DevCraft.Core.Launching.LaunchTargetsView>> GetLaunchTargetsAsync(Guid featureId, CancellationToken cancellationToken = default) =>
        GetAsync<DevCraft.Core.Launching.LaunchTargetsView>($"/api/features/{featureId}/launch-targets", cancellationToken);

    public Task<ApiResult<RepoGroupDetailsView>> GetRepoGroupDetailsAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<RepoGroupDetailsView>($"/api/repo-groups/{id}/details", cancellationToken);

    public Task<ApiResult<Repo>> CreateRepoAsync(Repo repo, CancellationToken cancellationToken = default) =>
        SendAsync<Repo>(HttpMethod.Post, "/api/repos", RepoBody(repo), cancellationToken);

    public Task<ApiResult<Repo>> UpdateRepoAsync(Repo repo, CancellationToken cancellationToken = default) =>
        SendAsync<Repo>(HttpMethod.Put, $"/api/repos/{repo.Id}", RepoBody(repo), cancellationToken);

    public Task<ApiResult<JsonObject>> DeleteRepoAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Delete, $"/api/repos/{id}", null, cancellationToken);

    public Task<ApiResult<RepoResetPreview>> GetRepoResetPreviewAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<RepoResetPreview>($"/api/repos/{id}/reset-preview", cancellationToken);

    public Task<ApiResult<JsonObject>> ResetRepoAsync(Guid id, RepoResetRequest request, CancellationToken cancellationToken = default) =>
        GatedAsync<JsonObject>(HttpMethod.Post, $"/api/repos/{id}/reset", request, cancellationToken);

    public Task<ApiResult<JsonObject>> RetryRepoCleanupAsync(Guid id, CancellationToken cancellationToken = default) =>
        GatedAsync<JsonObject>(HttpMethod.Post, $"/api/repos/{id}/cleanup/retry", null, cancellationToken);

    public Task<ApiResult<JsonObject>> UpdateRepoFromRemoteAsync(Guid id, CancellationToken cancellationToken = default) =>
        GatedAsync<JsonObject>(HttpMethod.Post, $"/api/repos/{id}/update", null, cancellationToken);

    /// <summary>Only the fields the service reads, so no navigation property is sent.</summary>
    private static JsonObject GroupBody(RepoGroup group) => new()
    {
        ["id"] = group.Id,
        ["name"] = group.Name,
        ["path"] = group.Path,
        ["sortOrder"] = group.SortOrder,
        ["forPrs"] = group.ForPrs,
    };

    private static JsonObject RepoBody(Repo repo) => new()
    {
        ["id"] = repo.Id,
        ["folderName"] = repo.FolderName,
        ["projectId"] = repo.ProjectId,
        ["repoGroupId"] = repo.RepoGroupId,
    };
}
