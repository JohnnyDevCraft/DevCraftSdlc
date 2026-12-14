using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

/// <summary>DevCraft Manager settings, status and actions (WI-128). Settings and status never make the service contact Manager.</summary>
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

    /// <summary>Asks the service to run a sync cycle now (202 when queued); it never waits for the cycle.</summary>
    Task<ApiResult> SyncManagerNowAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks for a reconciliation session. The service refuses (409) unless Manager publishes the <c>safe-full-sync</c>
    /// capability (D4, R25).
    /// </summary>
    Task<ApiResult> ReconcileManagerAsync(CancellationToken cancellationToken = default);

    /// <summary>One page of the held list with its filters (WI-151 TASK-104); stored values only.</summary>
    Task<ApiResult<ManagerHeldPageView>> GetManagerHeldAsync(ManagerHeldQueryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Acknowledged, pending, held and excluded counts per entity type and per Project (WI-151 TASK-104).</summary>
    Task<ApiResult<ManagerCompletenessView>> GetManagerCompletenessAsync(CancellationToken cancellationToken = default);

    /// <summary>Retries held records: one, a Project's or all (WI-151 TASK-057).</summary>
    Task<ApiResult<ManagerActionCountResponse>> RetryManagerHeldAsync(ManagerHeldRetryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Marks acknowledged records to be sent again (WI-151 TASK-057).</summary>
    Task<ApiResult<ManagerActionCountResponse>> ResendManagerRecordsAsync(ManagerResendApiRequest request, CancellationToken cancellationToken = default);

    /// <summary>Records Manager lacks per its inventory; reads Manager's data, so ask the operator first.</summary>
    Task<ApiResult<ManagerResendCandidatesView>> GetManagerResendCandidatesAsync(CancellationToken cancellationToken = default);
}
