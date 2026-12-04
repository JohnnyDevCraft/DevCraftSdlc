using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

/// <summary>The library rows <c>devcraft list</c> prints (Beta 12 TASK-029, AN-21).</summary>
public partial interface IDevCraftApiClient
{
    /// <summary><c>GET /api/library/{kind}</c> for skills, standards, architectures, governance or templates.</summary>
    Task<ApiResult<List<LibraryListItem>>> ListLibraryAsync(string kind, CancellationToken cancellationToken = default);
}
