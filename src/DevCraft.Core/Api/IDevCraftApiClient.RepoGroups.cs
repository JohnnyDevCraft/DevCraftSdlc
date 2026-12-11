using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

/// <summary>Repo Groups, repositories, group details, reset, retry and update from remote (Beta 12 TASK-040).</summary>
public partial interface IDevCraftApiClient
{
    Task<ApiResult<RepoGroup>> GetRepoGroupAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates a group; the response is <c>{ group, scan }</c> with the first scan report.</summary>
    Task<ApiResult<JsonObject>> CreateRepoGroupAsync(RepoGroup group, CancellationToken cancellationToken = default);

    Task<ApiResult<RepoGroup>> UpdateRepoGroupAsync(RepoGroup group, CancellationToken cancellationToken = default);

    Task<ApiResult<JsonObject>> DeleteRepoGroupAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The full scan report, as JSON, so every list the service returns can be shown.</summary>
    Task<ApiResult<JsonObject>> RescanRepoGroupAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Locks a Repo Group (idempotent): no new assignment until unlocked (WI-143 R4).</summary>
    Task<ApiResult<RepoGroup>> LockRepoGroupAsync(Guid id, string? note, CancellationToken cancellationToken = default);

    Task<ApiResult<RepoGroup>> UnlockRepoGroupAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Opens VS Code or a terminal at a stored copy on the service's machine (<c>POST /api/launch</c>, WI-143 R2, R5).</summary>
    Task<ApiResult<LaunchResponse>> LaunchAsync(LaunchRequest request, CancellationToken cancellationToken = default);

    /// <summary>The copies a Feature can open and whether each app can (WI-143 A3).</summary>
    Task<ApiResult<DevCraft.Core.Launching.LaunchTargetsView>> GetLaunchTargetsAsync(Guid featureId, CancellationToken cancellationToken = default);

    Task<ApiResult<RepoGroupDetailsView>> GetRepoGroupDetailsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<Repo>> CreateRepoAsync(Repo repo, CancellationToken cancellationToken = default);

    Task<ApiResult<Repo>> UpdateRepoAsync(Repo repo, CancellationToken cancellationToken = default);

    Task<ApiResult<JsonObject>> DeleteRepoAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<RepoResetPreview>> GetRepoResetPreviewAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Reset Repository inside the tick gate; a 409 warning means the holders changed since the preview.</summary>
    Task<ApiResult<JsonObject>> ResetRepoAsync(Guid id, RepoResetRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<JsonObject>> RetryRepoCleanupAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Fast-forwards the copy's current branch from its upstream, inside the tick gate (R4.6).</summary>
    Task<ApiResult<JsonObject>> UpdateRepoFromRemoteAsync(Guid id, CancellationToken cancellationToken = default);
}
