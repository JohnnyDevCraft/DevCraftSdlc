using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

/// <summary>The library kinds and the two library imports (Beta 12 TASK-062).</summary>
public partial interface IDevCraftApiClient
{
    Task<ApiResult<List<LibraryItemView>>> GetLibraryItemsAsync(LibraryKind kind, CancellationToken cancellationToken = default);

    Task<ApiResult<LibraryItemView>> GetLibraryItemAsync(LibraryKind kind, Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<LibraryItemView>> CreateLibraryItemAsync(LibraryKind kind, LibraryItemRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult<LibraryItemView>> UpdateLibraryItemAsync(LibraryKind kind, Guid id, LibraryItemRequest request, CancellationToken cancellationToken = default);

    Task<ApiResult> DeleteLibraryItemAsync(LibraryKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports a <c>.devcraft</c> library folder (<c>POST /api/library/import-v1</c>). A null folder sends no body, so
    /// the service imports its default profile exactly as before (R6.4).
    /// </summary>
    Task<ApiResult<LibraryImportResponse>> ImportLibraryFolderAsync(string? folder, CancellationToken cancellationToken = default);

    /// <summary>Imports a GitHub library repository (<c>POST /api/library/import-repo</c>); other hosts are refused (R6.5).</summary>
    Task<ApiResult<LibraryImportResponse>> ImportLibraryRepoAsync(string url, CancellationToken cancellationToken = default);
}
