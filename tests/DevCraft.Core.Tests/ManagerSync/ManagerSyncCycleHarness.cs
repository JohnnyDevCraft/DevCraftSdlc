using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Core.Tests.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>A whole <see cref="ManagerSyncCycle"/> over a disposable database, a <see cref="FakeManagerApi"/> and fake tokens.</summary>
internal sealed class ManagerSyncCycleHarness
{
    public const string ClientId = "desktop-client-0001";

    public ManagerSyncCycleHarness(ManagerSyncDb db, FakeManagerApi? api = null)
    {
        Db = db;
        Engine = new ManagerSyncTestEngine(db, api);
        Settings = new ManagerSyncSettingsStore(db, new ManagerOriginChange(Secrets, db.Clock), db.Clock);
        States = new ManagerSyncStateStore(db, db.Clock);
        Directives = new RecordingDirectiveProcessor(Api.Calls);
        Capabilities = new ManagerCapabilityRefresher(Api, States, Notifier, db.Clock, db.Store());
        Cycle = new ManagerSyncCycle(
            Settings,
            States,
            Api,
            Tokens,
            new ManagerEpochGuard(db, db.DataFolder, db.Clock),
            Engine.Scanner,
            Engine.Pusher,
            Directives,
            Capabilities,
            new ManagerSyncActivityCounter(db),
            new ManagerSyncClientInfo("2.0.0-beta.14", "2.0.0-beta.14"),
            new ManagerErrorRedactor(ManagerSyncGraph.HomeFolder, ManagerSyncGraph.DataFolder),
            Notifier,
            Log,
            db.Clock,
            Engine.Store);
    }

    public ManagerSyncDb Db { get; }

    public ManagerSyncTestEngine Engine { get; }

    public FakeManagerApi Api => Engine.Api;

    public RecordingSecretStore Secrets { get; } = new();

    public FakeManagerTokens Tokens { get; } = new();

    public CountingManagerSyncNotifier Notifier { get; } = new();

    public ManagerSyncCapturingLog Log { get; } = new();

    public ManagerSyncSettingsStore Settings { get; }

    public ManagerSyncStateStore States { get; }

    public RecordingDirectiveProcessor Directives { get; }

    public ManagerCapabilityRefresher Capabilities { get; }

    public ManagerSyncCycle Cycle { get; }

    /// <summary>Writes the state a finished Connect leaves on the default origin.</summary>
    public Task ConnectAsync(IReadOnlyList<string>? capabilities = null) => States.UpdateAsync(s =>
    {
        s.Origin = ManagerSyncDefaults.DefaultOrigin;
        s.ConnectionStatus = ManagerSyncConnectionStatus.Connected;
        s.DiscoveredClientId = ClientId;
        s.Capabilities = ManagerSyncCapabilities.Serialize(capabilities ?? []);
        s.ProtocolVersion = "1";
        s.LastCapabilityCheckAt = Db.Clock.UtcNow;
    });

    public Task<ManagerSyncCycleResult> RunAsync(bool reconcile = false) => Cycle.RunAsync(reconcile, CancellationToken.None);

    public Task<ManagerSyncState> StateAsync() => States.GetAsync();

    /// <summary>A valid discovery document for the default origin.</summary>
    public static Core.ManagerSync.Api.ManagerSyncDiscovery Discovery(string clientId = ClientId, params string[] capabilities) => new(
        clientId,
        ManagerSyncDefaults.DefaultOrigin + "/oauth/authorize",
        ManagerSyncDefaults.DefaultOrigin + "/oauth/token",
        ManagerOAuthDefaults.RedirectUri,
        ["sync"],
        "S256",
        "1",
        capabilities);
}
