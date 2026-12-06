using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>The typed Core client reads and writes the Manager endpoints as the CLI will (Phase 11).</summary>
[Collection("Service")]
public class ManagerApiClientTests
{
    [Fact]
    public async Task ReadsAndSavesManagerSettingsAndStatus()
    {
        using var factory = new ServiceFactory();
        var api = ServiceApiClients.Create(factory, out var recorder);

        var settings = await api.GetManagerSettingsAsync();
        var saved = await api.SaveManagerSettingsAsync(new ManagerSettingsRequest(UseDefaultOrigin: false, CustomOrigin: "https://manager.example.com/", IntervalSeconds: 90));
        var status = await api.GetManagerStatusAsync();
        var invalid = await api.SaveManagerSettingsAsync(new ManagerSettingsRequest(IntervalSeconds: 5));

        Assert.Equal(ApiResultKind.Ok, settings.Kind);
        Assert.Equal(ManagerSyncDefaults.DefaultOrigin, settings.Value!.EffectiveOrigin);
        Assert.Equal(ApiResultKind.Ok, saved.Kind);
        Assert.True(saved.Value!.OriginChanged);
        Assert.Equal("https://manager.example.com", saved.Value.Settings.EffectiveOrigin);
        Assert.Equal(90, saved.Value.Settings.IntervalSeconds);
        Assert.Equal(ApiResultKind.Ok, status.Kind);
        Assert.Equal(ManagerSyncConnectionStatus.NotConnected, status.Value!.Status);
        Assert.Equal(settings.Value.InstallationKey, status.Value.InstallationKey);
        Assert.Empty(status.Value.HeldRecords);
        Assert.Equal(ApiResultKind.BadInput, invalid.Kind);
        Assert.Contains("between 15 and 86400", invalid.Message);
        Assert.Equal(
            ["GET /api/manager/settings", "PUT /api/manager/settings", "GET /api/manager/status", "PUT /api/manager/settings"],
            recorder.Requests.Select(r => $"{r.Method} {r.Path}"));
    }
}
