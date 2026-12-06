using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>TEST-073 to TEST-076 (TASK-073, R11 to R13): token exchange, headless refresh and what is kept where.</summary>
public class ManagerTokenManagerTests
{
    private static readonly Guid Key = Guid.Parse("2f1c9a52-7d55-4b61-9c39-0b3f4a1d6e11");
    private static readonly ManagerTokenGrant Grant = new(new Uri("https://manager.example.com"), new Uri("https://manager.example.com/oauth/token"), "desktop-client", Key);
    private static readonly string Name = ManagerSyncSecretNames.RefreshToken(Key);

    private readonly FakeManagerSyncApi _api = new();
    private readonly RecordingSecretStore _secrets = new();
    private readonly RecordingLogSecrets _logSecrets = new();
    private readonly ManualClock _clock = new();

    private ManagerTokenManager Create(FakeGrantStore? grants = null) =>
        new(_api, _secrets, _logSecrets, grants ?? new FakeGrantStore(Grant), _clock);

    [Fact]
    public async Task SavesRefreshTokenBeforeUse()
    {
        var order = new List<string>();
        _secrets.OnWrite = order.Add;
        _api.OnCall = order.Add;
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        _api.Register = _ => throw new InvalidOperationException("not used");
        var tokens = Create();

        var exchanged = await tokens.ExchangeCodeAsync(Grant, "the-code", "the-verifier");
        order.Add("use:" + exchanged.Value!.AccessToken);

        Assert.Equal(["exchange", "store:" + Name, "use:access-1"], order);
        Assert.Equal("refresh-1", _secrets.Get(Name));
        Assert.Contains("the-code", _logSecrets.Secrets);
        Assert.Contains("the-verifier", _logSecrets.Secrets);
        Assert.Contains("access-1", _logSecrets.Secrets);
        Assert.Contains("refresh-1", _logSecrets.Secrets);

        // A refresh also stores the rotated refresh token before the new access token is handed out.
        order.Clear();
        _clock.Advance(TimeSpan.FromHours(12));
        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.Tokens("access-2", "refresh-2"));
        var refreshed = await tokens.GetAccessTokenAsync(CancellationToken.None);
        order.Add("use:" + refreshed);

        Assert.Equal(["refresh", "store:" + Name, "use:access-2"], order);
        Assert.Equal("refresh-1", _api.Refreshes.Single().RefreshToken);
    }

    [Fact]
    public async Task AccessTokenIsNotHandedOutWhenTheStoreWriteFails()
    {
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        _secrets.Unavailable = true;
        var tokens = Create();

        var exchanged = await tokens.ExchangeCodeAsync(Grant, "the-code", "the-verifier");

        Assert.False(exchanged.Succeeded);
        Assert.Equal(ManagerSyncErrorKind.ReconnectRequired, exchanged.Error!.Kind);
        Assert.Contains("protected storage", exchanged.Error.Message, StringComparison.OrdinalIgnoreCase);
        _secrets.Unavailable = false;
        await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SingleRefreshUnderConcurrency()
    {
        _secrets.Set(Name, "refresh-0");
        var release = new TaskCompletionSource();
        _api.Refresh = async _ =>
        {
            await release.Task;
            return FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        };
        var tokens = Create();

        var callers = Enumerable.Range(0, 10).Select(_ => Task.Run(() => tokens.GetAccessTokenAsync(CancellationToken.None))).ToList();
        await Task.Delay(100);
        release.SetResult();
        var results = await Task.WhenAll(callers);

        Assert.Equal(1, _api.RefreshCalls);
        Assert.All(results, token => Assert.Equal("access-1", token));
    }

    [Fact]
    public async Task RefreshesOnlyWithinFiveMinutesOfExpiry()
    {
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1", expiresIn: 3600);
        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.Tokens("access-2", "refresh-2", expiresIn: 3600));
        var tokens = Create();
        await tokens.ExchangeCodeAsync(Grant, "c", "v");

        _clock.Advance(TimeSpan.FromMinutes(54));
        Assert.Equal("access-1", await tokens.GetAccessTokenAsync(CancellationToken.None));
        _clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        Assert.Equal("access-2", await tokens.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(1, _api.RefreshCalls);
    }

    [Fact]
    public async Task UnauthorizedForcesOneRefreshForConcurrentCallers()
    {
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        var sent = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _api.Refresh = async _ =>
        {
            sent.TrySetResult();
            await release.Task;
            return FakeManagerSyncApi.Tokens("access-2", "refresh-2");
        };
        var tokens = Create();
        await tokens.ExchangeCodeAsync(Grant, "c", "v");

        // Every caller is started on this thread: each reads the rejected token (access-1) and queues on the gate before
        // its first await, all while the one refresh is held open. No timing involved.
        var callers = Enumerable.Range(0, 5).Select(_ => tokens.RefreshAfterUnauthorizedAsync(CancellationToken.None)).ToList();
        await sent.Task;
        Assert.All(callers, caller => Assert.False(caller.IsCompleted));
        release.SetResult();
        var results = await Task.WhenAll(callers);

        Assert.Equal(1, _api.RefreshCalls);
        Assert.All(results, token => Assert.Equal("access-2", token));
    }

    [Fact]
    public async Task InvalidGrantMarksRevoked_5xxBacksOff()
    {
        _secrets.Set(Name, "refresh-0");
        var grants = new FakeGrantStore(Grant);
        var tokens = Create(grants);

        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.TokenError(ManagerSyncErrorKind.ServerFailure, 500));
        var serverFailure = await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(ManagerSyncErrorKind.ServerFailure, serverFailure.Kind);
        Assert.Empty(grants.ReconnectReasons);
        Assert.Equal("refresh-0", _secrets.Get(Name));

        // Backoff: no token request until the retry time has passed; never an automatic retry.
        await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(1, _api.RefreshCalls);
        _clock.Advance(ManagerTokenManager.FirstBackoff);
        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.TokenError(ManagerSyncErrorKind.RateLimited, 429));
        Assert.Equal(ManagerSyncErrorKind.ServerFailure, (await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None))).Kind);
        Assert.Equal(2, _api.RefreshCalls);
        Assert.Empty(grants.ReconnectReasons);

        // Only invalid_grant (or another OAuth refusal) means the grant is gone.
        _clock.Advance(ManagerTokenManager.MaxBackoff);
        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.TokenError(ManagerSyncErrorKind.InvalidGrant, 400));
        var revoked = await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(ManagerSyncErrorKind.ReconnectRequired, revoked.Kind);
        Assert.Single(grants.ReconnectReasons);
    }

    [Fact]
    public async Task OAuthRejectedAlsoAsksForReconnection()
    {
        _secrets.Set(Name, "refresh-0");
        var grants = new FakeGrantStore(Grant);
        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.TokenError(ManagerSyncErrorKind.OAuthRejected, 401));

        var error = await Assert.ThrowsAsync<ManagerSyncTokenException>(() => Create(grants).GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(ManagerSyncErrorKind.ReconnectRequired, error.Kind);
        Assert.Single(grants.ReconnectReasons);
    }

    [Fact]
    public async Task RotatedRefreshTokenIsSavedWhenTheCallerCancelsMidRefresh()
    {
        // S3 (R12): Passport revokes the old refresh token as soon as it reads the request, so the answer must not be dropped.
        _secrets.Set(Name, "refresh-0");
        var sent = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _api.RefreshWithCancellation = async (_, cancellationToken) =>
        {
            sent.SetResult();
            await release.Task.WaitAsync(cancellationToken);
            return FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        };
        var tokens = Create();
        using var stopping = new CancellationTokenSource();

        var refresh = tokens.GetAccessTokenAsync(stopping.Token);
        await sent.Task;
        await stopping.CancelAsync();
        release.SetResult();
        try
        {
            await refresh;
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal("refresh-1", _secrets.Get(Name));
    }

    [Fact]
    public async Task CodeExchangeIsNotCancelledByTheCaller()
    {
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        using var caller = new CancellationTokenSource();

        await Create().ExchangeCodeAsync(Grant, "c", "v", caller.Token);

        Assert.False(_api.ExchangeCancellations.Single().CanBeCanceled);
    }

    [Fact]
    public async Task CallContextSurvivesAForgetQueuedDuringTheRefresh()
    {
        // N5: the context is built in the same gated section as the refresh, so a Forget waiting on the gate cannot empty it.
        _secrets.Set(Name, "refresh-0");
        var sent = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _api.Refresh = async _ =>
        {
            sent.SetResult();
            await release.Task;
            return FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        };
        var tokens = Create();

        var context = tokens.GetCallContextAsync(CancellationToken.None);
        await sent.Task;
        var forget = tokens.ForgetAsync();
        release.SetResult();
        await forget;

        Assert.Equal("access-1", (await context).AccessToken);
    }

    [Fact]
    public async Task NotConnectedAsksForReconnectionWithoutCallingManager()
    {
        var grants = new FakeGrantStore(null);
        var error = await Assert.ThrowsAsync<ManagerSyncTokenException>(() => Create(grants).GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(ManagerSyncErrorKind.ReconnectRequired, error.Kind);
        Assert.Equal(0, _api.RefreshCalls);
        Assert.Empty(grants.ReconnectReasons);
    }

    [Fact]
    public async Task AccessTokenNeverPersisted()
    {
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        _api.Refresh = _ => Task.FromResult(FakeManagerSyncApi.Tokens("access-2", "refresh-2"));
        var tokens = Create();

        await tokens.ExchangeCodeAsync(Grant, "c", "v");
        await tokens.RefreshAfterUnauthorizedAsync(CancellationToken.None);

        Assert.Equal([(Name, "refresh-1"), (Name, "refresh-2")], _secrets.Writes);
        Assert.DoesNotContain(_secrets.Writes, w => w.Value.StartsWith("access", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SignOutForgetsTheAccessTokenAndDeletesTheStoredToken()
    {
        _api.Exchange = _ => FakeManagerSyncApi.Tokens("access-1", "refresh-1");
        var tokens = Create(new FakeGrantStore(null));
        await tokens.ExchangeCodeAsync(Grant, "c", "v");

        await tokens.SignOutAsync(Key);

        Assert.Null(_secrets.Get(Name));
        await Assert.ThrowsAsync<ManagerSyncTokenException>(() => tokens.GetAccessTokenAsync(CancellationToken.None));
    }
}
