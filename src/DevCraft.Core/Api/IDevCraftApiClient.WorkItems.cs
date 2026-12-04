using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

/// <summary>Work Item calls (Beta 12 TASK-032, R3.1 to R3.9).</summary>
public partial interface IDevCraftApiClient
{
    /// <summary><c>GET /api/workitems</c>, or only one Project's items (multi-project items included) with <paramref name="projectId"/>.</summary>
    Task<ApiResult<List<WorkItemSummary>>> GetWorkItemsAsync(Guid? projectId = null, CancellationToken cancellationToken = default);

    Task<ApiResult<WorkItemDetail>> GetWorkItemAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates a Work Item; the request's Project list is the initial set of links.</summary>
    Task<ApiResult<WorkItemSummary>> CreateWorkItemAsync(WorkItemRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the Work Item's fields. The Project list is never sent, because a list replaces every link; links change
    /// only through the per-link calls (AN-02).
    /// </summary>
    Task<ApiResult<WorkItemSummary>> UpdateWorkItemAsync(Guid id, WorkItemRequest request, CancellationToken cancellationToken = default);

    /// <summary>Links one Project; a change to initialized work asks the operator through <paramref name="askOperator"/>.</summary>
    Task<ApiResult> AddWorkItemProjectAsync(Guid id, Guid projectId, bool writes, Func<string, bool> askOperator, CancellationToken cancellationToken = default);

    /// <summary>Sets one link to Writes or Reference Only.</summary>
    Task<ApiResult> SetWorkItemProjectWritesAsync(Guid id, Guid projectId, bool writes, Func<string, bool> askOperator, CancellationToken cancellationToken = default);

    /// <summary>Removes one link.</summary>
    Task<ApiResult> RemoveWorkItemProjectAsync(Guid id, Guid projectId, Func<string, bool> askOperator, CancellationToken cancellationToken = default);

    Task<ApiResult> MarkWorkItemReadyAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> CancelWorkItemAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Starts the tracker import of an existing Work Item from a URL or ID.</summary>
    Task<ApiResult> ImportWorkItemFromTrackerAsync(Guid id, string reference, CancellationToken cancellationToken = default);

    /// <summary>Opens WorkItem Init in the operator's terminal after an init failure.</summary>
    Task<ApiResult> StartWorkItemInitInteractiveAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult> RerunWorkItemInitAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Dismisses the last error. <paramref name="errorAt"/> is the <c>lastErrorAt</c> text exactly as the detail JSON had
    /// it (the service compares it to the tick), or null for an error without one.
    /// </summary>
    Task<ApiResult> DismissWorkItemErrorAsync(Guid id, string? errorAt, CancellationToken cancellationToken = default);

    /// <summary>Creates a Work Item from a tracker URL and starts its import agent, chosen by ids.</summary>
    Task<ApiResult<WorkItemImportUrlResult>> ImportWorkItemFromUrlAsync(ImportUrlRequest request, CancellationToken cancellationToken = default);

    /// <summary>Releases a Feature's working copy (no git command runs).</summary>
    Task<ApiResult> ReleaseFeatureCopyAsync(Guid featureId, CancellationToken cancellationToken = default);

    /// <summary>Commits, pushes and switches the copy to the base branch, then releases it.</summary>
    Task<ApiResult> MakeSafeReleaseFeatureCopyAsync(Guid featureId, CancellationToken cancellationToken = default);
}
