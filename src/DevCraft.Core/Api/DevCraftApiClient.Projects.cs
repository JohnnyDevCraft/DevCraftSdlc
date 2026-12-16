using System.Text.Json.Nodes;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<Project>> GetProjectAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<Project>($"/api/projects/{id}", cancellationToken);

    public Task<ApiResult<JsonObject>> GetProjectJsonAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<JsonObject>($"/api/projects/{id}", cancellationToken);

    public Task<ApiResult<Project>> CreateProjectAsync(Project project, CancellationToken cancellationToken = default) =>
        SendAsync<Project>(HttpMethod.Post, "/api/projects", ProjectBody(project), cancellationToken);

    public Task<ApiResult<Project>> UpdateProjectJsonAsync(Guid id, JsonObject project, CancellationToken cancellationToken = default) =>
        SendAsync<Project>(HttpMethod.Put, $"/api/projects/{id}", project, cancellationToken);

    public Task<ApiResult<JsonObject>> SetProjectSyncWithoutRemoteAsync(Guid id, bool enabled, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Put, $"/api/projects/{id}/sync-without-remote", new Contracts.SyncWithoutRemoteRequest(enabled), cancellationToken);

    public Task<ApiResult<JsonObject>> SetProjectAutoMergeAsync(Guid id, bool enabled, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Put, $"/api/projects/{id}/auto-merge", new Contracts.AutoMergeSwitchRequest(enabled), cancellationToken);

    public Task<ApiResult<JsonObject>> DeleteProjectAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Delete, $"/api/projects/{id}", null, cancellationToken);

    public Task<ApiResult<ProjectLinks>> GetProjectLinksAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<ProjectLinks>($"/api/projects/{id}/links", cancellationToken);

    public Task<ApiResult<JsonObject>> SaveProjectLinksAsync(Guid id, ProjectLinks links, CancellationToken cancellationToken = default) =>
        SendAsync<JsonObject>(HttpMethod.Put, $"/api/projects/{id}/links", links, cancellationToken);

    public Task<ApiResult<ProjectImportResult>> ImportProjectsV1Async(CancellationToken cancellationToken = default) =>
        GatedAsync<ProjectImportResult>(HttpMethod.Post, "/api/projects/import-v1", null, cancellationToken);

    public Task<ApiResult<List<T>>> GetLibraryOptionsAsync<T>(string kind, CancellationToken cancellationToken = default)
        where T : LibraryItem =>
        GetAsync<List<T>>($"/api/library/{Uri.EscapeDataString(kind)}", cancellationToken);

    /// <summary>The project's own fields, without the navigation lists.</summary>
    private static JsonObject ProjectBody(Project project) => new()
    {
        ["id"] = project.Id,
        ["name"] = project.Name,
        ["remoteRepoUrl"] = project.RemoteRepoUrl,
        ["description"] = project.Description,
        ["architecture"] = project.Architecture,
        ["discovery"] = project.Discovery,
        ["theme"] = project.Theme,
        ["design"] = project.Design,
        ["standards"] = project.Standards,
        ["model"] = project.Model,
        ["governance"] = project.Governance,
    };
}
