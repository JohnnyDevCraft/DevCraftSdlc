using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

/// <summary>Board, feature detail, documents, log, images, export and the card actions (Beta 12 TASK-020).</summary>
public partial interface IDevCraftApiClient
{
    /// <summary><c>GET /api/board</c>; with <paramref name="includeClosed"/> the Complete and Canceled columns too.</summary>
    Task<ApiResult<BoardResponse>> GetBoardAsync(bool includeClosed = false, CancellationToken cancellationToken = default);

    Task<ApiResult<FeatureDetailResponse>> GetFeatureAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary><c>GET /api/features/{id}/context</c>: everything an agent needs about the Feature.</summary>
    Task<ApiResult<FeatureManifest>> GetFeatureContextAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<LogResolutionState>> ResolveFeatureLogAsync(Guid id, Guid logId, string note, CancellationToken cancellationToken = default);

    Task<ApiResult<LogResolutionState>> ReopenFeatureLogAsync(Guid id, Guid logId, CancellationToken cancellationToken = default);

    Task<ApiResult> SaveFeatureDocAsync(Guid id, FileType type, string contents, CancellationToken cancellationToken = default);

    /// <summary>Posts an operator comment to the Feature log.</summary>
    Task<ApiResult> AddFeatureLogAsync(Guid id, string comment, CancellationToken cancellationToken = default);

    /// <summary>Uploads an image file as multipart form data (field <c>file</c>).</summary>
    Task<ApiResult<FeatureImageUpload>> UploadFeatureImageAsync(Guid id, string filePath, CancellationToken cancellationToken = default);

    /// <summary>The Feature as one Markdown document (text, not JSON).</summary>
    Task<ApiResult<string>> ExportFeatureAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> RunFeatureAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> UnblockFeatureAsync(Guid id, string? comment, CancellationToken cancellationToken = default);

    Task<ApiResult> ReturnFeatureAsync(Guid id, string comment, CancellationToken cancellationToken = default);

    /// <summary>Approval to Complete: always sent unconfirmed first, so the merge check runs.</summary>
    /// <summary>
    /// Merge Locally (WI-143 R10): the response body is parsed for every answer, so a 409 preview or refusal carries its
    /// <see cref="MergeLocallyResponse"/> too.
    /// </summary>
    Task<ApiResult<MergeLocallyResponse>> MergeLocallyAsync(Guid id, MergeLocallyRequest request, CancellationToken cancellationToken = default);

    /// <summary>Re-reads the repository and records a merge made by hand (WI-143 R10.7).</summary>
    Task<ApiResult<MergeLocallyResponse>> RecheckLocalMergeAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> CompleteFeatureAsync(Guid id, Func<string, bool> askOperator, CancellationToken cancellationToken = default);

    /// <summary>Implementation to Approval or Complete; the service always asks first.</summary>
    Task<ApiResult> MoveFeatureAsync(Guid id, FeatureStatus target, Func<string, bool> askOperator, CancellationToken cancellationToken = default);

    Task<ApiResult> CancelFeatureAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> ReleaseCopyAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> MakeSafeReleaseAsync(Guid id, CancellationToken cancellationToken = default);
}
