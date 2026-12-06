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
}
