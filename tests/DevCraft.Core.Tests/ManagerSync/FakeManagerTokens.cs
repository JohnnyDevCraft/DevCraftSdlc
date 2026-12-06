using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>An access token provider for the sync cycle tests: hands out numbered tokens or throws a scripted failure.</summary>
internal sealed class FakeManagerTokens : IManagerAccessTokenProvider
{
    private int _issued = 1;

    /// <summary>When set, every token request throws this.</summary>
    public ManagerSyncTokenException? Failure { get; set; }

    public int Refreshes { get; private set; }

    public string Current => $"access-token-{_issued}";

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken) =>
        Failure is not null ? throw Failure : Task.FromResult(Current);

    public Task<string> RefreshAfterUnauthorizedAsync(CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Refreshes++;
        _issued++;
        return Task.FromResult(Current);
    }

    public static ManagerSyncTokenException Revoked() =>
        new(ManagerSyncErrorKind.ReconnectRequired, "The Manager sign-in is no longer valid. Connect to DevCraft Manager again.");
}
