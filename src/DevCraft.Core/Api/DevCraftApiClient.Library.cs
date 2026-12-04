using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<List<LibraryItemView>>> GetLibraryItemsAsync(LibraryKind kind, CancellationToken cancellationToken = default) =>
        GetAsync<List<LibraryItemView>>(LibraryRoute(kind), cancellationToken);

    public Task<ApiResult<LibraryItemView>> GetLibraryItemAsync(LibraryKind kind, Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<LibraryItemView>($"{LibraryRoute(kind)}/{id}", cancellationToken);

    public Task<ApiResult<LibraryItemView>> CreateLibraryItemAsync(LibraryKind kind, LibraryItemRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<LibraryItemView>(HttpMethod.Post, LibraryRoute(kind), request, cancellationToken);

    public Task<ApiResult<LibraryItemView>> UpdateLibraryItemAsync(LibraryKind kind, Guid id, LibraryItemRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<LibraryItemView>(HttpMethod.Put, $"{LibraryRoute(kind)}/{id}", request, cancellationToken);

    public Task<ApiResult> DeleteLibraryItemAsync(LibraryKind kind, Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Delete, $"{LibraryRoute(kind)}/{id}", null, cancellationToken);

    public Task<ApiResult<LibraryImportResponse>> ImportLibraryFolderAsync(string? folder, CancellationToken cancellationToken = default) =>
        SendAsync<LibraryImportResponse>(HttpMethod.Post, "/api/library/import-v1",
            folder is null ? null : new LibraryFolderImportRequest(folder), cancellationToken);

    public Task<ApiResult<LibraryImportResponse>> ImportLibraryRepoAsync(string url, CancellationToken cancellationToken = default) =>
        SendAsync<LibraryImportResponse>(HttpMethod.Post, "/api/library/import-repo", new LibraryRepoImportRequest(url), cancellationToken);

    private static string LibraryRoute(LibraryKind kind) => $"/api/library/{kind.Route()}";
}
