using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

/// <summary>DevCraft Manager settings and status (WI-128). None of these calls makes the service contact Manager.</summary>
public partial interface IDevCraftApiClient
{
    Task<ApiResult<ManagerSettingsView>> GetManagerSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the fields that are set; null fields keep their value. A new origin resets the connection (R3).</summary>
    Task<ApiResult<ManagerSettingsSaveResponse>> SaveManagerSettingsAsync(ManagerSettingsRequest request, CancellationToken cancellationToken = default);

    /// <summary>Stored status only (R6): connection, installation, last push and pull, held records, redacted error.</summary>
    Task<ApiResult<ManagerStatusView>> GetManagerStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts a sign-in: the service checks the Manager's desktop client and returns the page to open in the browser.</summary>
    Task<ApiResult<ManagerConnectResponse>> ConnectManagerAsync(CancellationToken cancellationToken = default);

    /// <summary>Tells Manager when it can and always removes the local sign-in; local work data is kept (R14).</summary>
    Task<ApiResult<ManagerDisconnectResponse>> DisconnectManagerAsync(CancellationToken cancellationToken = default);
}
