using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>Review N4 (A5): the grant after a restart uses the token URL stored at Connect, so a discovery outage cannot stop refresh.</summary>
public sealed class ManagerSyncGrantStoreTests : IDisposable
{
    private static readonly string TokenUrl = ManagerSyncDefaults.DefaultOrigin + "/oauth/token";

    private readonly ManagerSyncDb _db = new();
    private readonly FakeManagerSyncApi _api = new();
    private readonly ManagerSyncStateStore _states;
    private readonly ManagerSyncGrantStore _grants;

    public ManagerSyncGrantStoreTests()
    {
        _states = new ManagerSyncStateStore(_db, _db.Clock);
        var settings = new ManagerSyncSettingsStore(_db, new ManagerOriginChange(new RecordingSecretStore(), _db.Clock), _db.Clock);
        _grants = new ManagerSyncGrantStore(settings, _states, _api, new CountingManagerSyncNotifier(), _db.Clock);
    }

    [Fact]
    public async Task StoredTokenUrlNeedsNoDiscovery()
    {
        await ConnectedAsync(TokenUrl);
        _api.Discovery = _ => ManagerSyncResult<ManagerSyncDiscovery>.Failure(new ManagerSyncError(ManagerSyncErrorKind.ServerFailure, 503, "down"));

        var grant = await _grants.LoadAsync(CancellationToken.None);

        Assert.Equal(new Uri(TokenUrl), grant.TokenUrl);
        Assert.Equal(ManagerSyncCycleHarness.ClientId, grant.ClientId);
        Assert.Equal(0, _api.DiscoveryCalls);
    }

    [Fact]
    public async Task ConnectionWithoutStoredTokenUrlFallsBackToDiscovery()
    {
        await ConnectedAsync(tokenUrl: null);
        _api.Discovery = _ => ManagerSyncResult<ManagerSyncDiscovery>.Success(ManagerSyncCycleHarness.Discovery(), 200);

        var grant = await _grants.LoadAsync(CancellationToken.None);

        Assert.Equal(new Uri(TokenUrl), grant.TokenUrl);
        Assert.Equal(1, _api.DiscoveryCalls);
    }

    public void Dispose() => _db.Dispose();

    private Task ConnectedAsync(string? tokenUrl) => _states.UpdateAsync(s =>
    {
        s.Origin = ManagerSyncDefaults.DefaultOrigin;
        s.ConnectionStatus = ManagerSyncConnectionStatus.Connected;
        s.DiscoveredClientId = ManagerSyncCycleHarness.ClientId;
        s.TokenUrl = tokenUrl;
    });
}
