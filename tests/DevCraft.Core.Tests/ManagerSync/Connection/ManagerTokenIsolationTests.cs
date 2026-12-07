using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>TEST-080a (A16, R11): two installations under one OS user never share or overwrite a refresh token.</summary>
public class ManagerTokenIsolationTests
{
    [Fact]
    public async Task InstallationsKeepSeparateTokens()
    {
        var secrets = new RecordingSecretStore();
        var clock = new ManualClock();
        var keyA = Guid.Parse("aaaaaaaa-1111-4111-8111-aaaaaaaaaaaa");
        var keyB = Guid.Parse("bbbbbbbb-2222-4222-8222-bbbbbbbbbbbb");
        var grantA = new ManagerTokenGrant(new Uri("https://manager.example.com"), new Uri("https://manager.example.com/oauth/token"), "desktop", keyA);
        var grantB = grantA with { InstallationKey = keyB };
        var apiA = new FakeManagerSyncApi { Exchange = _ => FakeManagerSyncApi.Tokens("access-a", "refresh-a") };
        var apiB = new FakeManagerSyncApi { Exchange = _ => FakeManagerSyncApi.Tokens("access-b", "refresh-b") };
        var tokensA = new ManagerTokenManager(apiA, secrets, new RecordingLogSecrets(), new FakeGrantStore(grantA), clock);
        var tokensB = new ManagerTokenManager(apiB, secrets, new RecordingLogSecrets(), new FakeGrantStore(grantB), clock);

        await tokensA.ExchangeCodeAsync(grantA, "code-a", "verifier-a");
        await tokensB.ExchangeCodeAsync(grantB, "code-b", "verifier-b");

        Assert.Equal("refresh-a", secrets.Get(ManagerSyncSecretNames.RefreshToken(keyA)));
        Assert.Equal("refresh-b", secrets.Get(ManagerSyncSecretNames.RefreshToken(keyB)));

        // After a restart each one refreshes with its own token.
        var restartedA = new ManagerTokenManager(apiA, secrets, new RecordingLogSecrets(), new FakeGrantStore(grantA), clock);
        apiA.Refresh = _ => Task.FromResult(FakeManagerSyncApi.Tokens("access-a2", "refresh-a2"));
        await restartedA.GetAccessTokenAsync(CancellationToken.None);
        Assert.Equal("refresh-a", apiA.Refreshes.Single().RefreshToken);

        await restartedA.SignOutAsync(keyA);

        Assert.Null(secrets.Get(ManagerSyncSecretNames.RefreshToken(keyA)));
        Assert.Equal("refresh-b", secrets.Get(ManagerSyncSecretNames.RefreshToken(keyB)));
        Assert.Equal("access-b", await tokensB.GetAccessTokenAsync(CancellationToken.None));
    }
}
