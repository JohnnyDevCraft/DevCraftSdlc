using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<ManagerSettingsView>> GetManagerSettingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ManagerSettingsView>("/api/manager/settings", cancellationToken);

    public Task<ApiResult<ManagerSettingsSaveResponse>> SaveManagerSettingsAsync(ManagerSettingsRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ManagerSettingsSaveResponse>(HttpMethod.Put, "/api/manager/settings", request, cancellationToken);

    public Task<ApiResult<ManagerStatusView>> GetManagerStatusAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ManagerStatusView>("/api/manager/status", cancellationToken);

    public Task<ApiResult<ManagerConnectResponse>> ConnectManagerAsync(CancellationToken cancellationToken = default) =>
        SendAsync<ManagerConnectResponse>(HttpMethod.Post, "/api/manager/connect", null, cancellationToken);

    public Task<ApiResult<ManagerDisconnectResponse>> DisconnectManagerAsync(CancellationToken cancellationToken = default) =>
        SendAsync<ManagerDisconnectResponse>(HttpMethod.Delete, "/api/manager/connection", null, cancellationToken);

    public Task<ApiResult> SyncManagerNowAsync(CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, "/api/manager/sync", null, cancellationToken);

    public Task<ApiResult> ReconcileManagerAsync(CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Post, "/api/manager/reconcile", null, cancellationToken);

    public Task<ApiResult<ManagerActionCountResponse>> RetryManagerHeldAsync(ManagerHeldRetryRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ManagerActionCountResponse>(HttpMethod.Post, "/api/manager/held/retry", request, cancellationToken);

    public Task<ApiResult<ManagerActionCountResponse>> ResendManagerRecordsAsync(ManagerResendApiRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ManagerActionCountResponse>(HttpMethod.Post, "/api/manager/resend", request, cancellationToken);

    public Task<ApiResult<ManagerResendCandidatesView>> GetManagerResendCandidatesAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ManagerResendCandidatesView>("/api/manager/resend-candidates", cancellationToken);

    public Task<ApiResult<ManagerHeldPageView>> GetManagerHeldAsync(ManagerHeldQueryRequest request, CancellationToken cancellationToken = default) =>
        GetAsync<ManagerHeldPageView>("/api/manager/held" + request.ToQueryString(), cancellationToken);

    public Task<ApiResult<ManagerCompletenessView>> GetManagerCompletenessAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ManagerCompletenessView>("/api/manager/completeness", cancellationToken);
}
