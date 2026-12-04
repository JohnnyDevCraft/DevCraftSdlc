using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<List<LibraryListItem>>> ListLibraryAsync(string kind, CancellationToken cancellationToken = default) =>
        GetAsync<List<LibraryListItem>>($"/api/library/{Uri.EscapeDataString(kind)}", cancellationToken);
}
