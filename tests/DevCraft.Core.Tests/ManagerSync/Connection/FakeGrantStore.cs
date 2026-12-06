using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>A grant store that hands out one grant (or none) and records when the grant is marked revoked.</summary>
public sealed class FakeGrantStore(ManagerTokenGrant? grant) : IManagerGrantStore
{
    public List<string> ReconnectReasons { get; } = [];

    public int Loads { get; private set; }

    public Task<ManagerTokenGrant> LoadAsync(CancellationToken cancellationToken)
    {
        Loads++;
        return grant is null
            ? throw new ManagerSyncTokenException(ManagerSyncErrorKind.ReconnectRequired, "DevCraft is not connected to Manager.")
            : Task.FromResult(grant);
    }

    public Task MarkReconnectRequiredAsync(string reason, CancellationToken cancellationToken)
    {
        lock (ReconnectReasons)
        {
            ReconnectReasons.Add(reason);
        }

        return Task.CompletedTask;
    }
}
