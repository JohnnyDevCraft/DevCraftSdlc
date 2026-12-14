using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

/// <summary>Projects: CRUD, documents, library links and the Version 1 import (Beta 12 TASK-040).</summary>
public partial interface IDevCraftApiClient
{
    Task<ApiResult<Project>> GetProjectAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The project as raw JSON, for read-change-write saves that keep every field the CLI does not show.</summary>
    Task<ApiResult<JsonObject>> GetProjectJsonAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<Project>> CreateProjectAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>Saves the whole project record (the service replaces every field it reads).</summary>
    Task<ApiResult<Project>> UpdateProjectJsonAsync(Guid id, JsonObject project, CancellationToken cancellationToken = default);

    /// <summary>Turns this Project's automatic merge on or off; the general update never does (WI-145 R1).</summary>
    Task<ApiResult<JsonObject>> SetProjectAutoMergeAsync(Guid id, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>The Project's "Sync without a remote" switch (WI-151 R15); ask the operator first.</summary>
    Task<ApiResult<JsonObject>> SetProjectSyncWithoutRemoteAsync(Guid id, bool enabled, CancellationToken cancellationToken = default);

    Task<ApiResult<JsonObject>> DeleteProjectAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<ProjectLinks>> GetProjectLinksAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Replaces the three link lists at once, as the UI's Save does.</summary>
    Task<ApiResult<JsonObject>> SaveProjectLinksAsync(Guid id, ProjectLinks links, CancellationToken cancellationToken = default);

    /// <summary>Imports DevCraft 1.x projects; runs inside the tick gate.</summary>
    Task<ApiResult<ProjectImportResult>> ImportProjectsV1Async(CancellationToken cancellationToken = default);

    /// <summary>
    /// The items of one library kind (<c>standards</c>, <c>architectures</c>, <c>governance</c>, <c>templates</c>) for
    /// project links and Create Project.
    /// </summary>
    Task<ApiResult<List<T>>> GetLibraryOptionsAsync<T>(string kind, CancellationToken cancellationToken = default)
        where T : LibraryItem;
}
