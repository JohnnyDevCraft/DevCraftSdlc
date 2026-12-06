using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TASK-103 (Research T5 cycle order, A8, A9, R13): what one sync cycle does, in which order, and when it stops.</summary>
public class ManagerSyncCycleTests
{
    [Fact]
    public async Task RunsInContractOrderAndRecordsTheServerClockOffset()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.ServerTime = new DateTimeOffset(ManagerSyncDb.Start.AddMinutes(10));
        harness.Api.RemoteDirectivesEnabled = true;
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Succeeded, result.Outcome);
        var calls = harness.Api.Calls.Distinct().ToList();
        Assert.Equal(["heartbeat", "current", "directives:process", "session", "batch", "complete", "directives:flush"], calls);

        var context = harness.Directives.Processed.Single();
        Assert.Equal(TimeSpan.FromMinutes(10), context.ServerClockOffset);
        Assert.True(context.ServerDirectivesEnabled);
        Assert.Equal(ManagerSyncDefaults.DefaultOrigin, context.Origin);
        var call = await context.CallContext(CancellationToken.None);
        Assert.Equal(harness.Tokens.Current, call.AccessToken);
        Assert.Equal((await harness.Settings.GetAsync()).InstallationKey, call.InstallationKey);
        Assert.Same(context, harness.Directives.Flushed.Single());

        var state = await harness.StateAsync();
        Assert.Equal(600_000, state.ClockOffsetMilliseconds);
        Assert.Equal(ManagerSyncConnectionStatus.Connected, state.ConnectionStatus);
        Assert.Equal(ManagerSyncDb.Start, state.LastPushAt);
        Assert.Equal(ManagerSyncDb.Start, state.LastPullAt);
        Assert.True(state.ServerDirectivesEnabled);
        Assert.Null(state.LastError);
        Assert.Equal(7, harness.Api.ProcessedRecords.Count());
        Assert.True(harness.Notifier.Count > 0);
    }

    /// <summary>The waiting directive count has one owner: the heartbeat answer recorded by the cycle (review N3).</summary>
    [Fact]
    public async Task HeartbeatRecordsThePendingDirectiveCount()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.OnHeartbeat = () => ManagerSyncResult<ManagerSyncHeartbeatResult>.Success(
            new ManagerSyncHeartbeatResult(ManagerSyncInstallationStatus.Online, 3, harness.Api.ServerTime), 200);
        await harness.ConnectAsync();

        await harness.RunAsync();

        Assert.Equal(3, (await harness.StateAsync()).PendingDirectiveCount);
    }

    [Fact]
    public async Task FailedHeartbeatSkipsDirectivesButStillPushesAndFlushes()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.OnHeartbeat = () => FakeManagerApi.Fail<ManagerSyncHeartbeatResult>(ManagerSyncErrorKind.ServerFailure, 503, "Manager failed with HTTP 503; sync will retry later.");
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Failed, result.Outcome);
        Assert.Empty(harness.Directives.Processed);
        Assert.Single(harness.Directives.Flushed);
        Assert.DoesNotContain("current", harness.Api.Calls);
        Assert.Contains("batch", harness.Api.Calls);
        var state = await harness.StateAsync();
        Assert.Equal(ManagerSyncConnectionStatus.Error, state.ConnectionStatus);
        Assert.Equal("Manager failed with HTTP 503; sync will retry later.", state.LastError);
        Assert.Equal(ManagerSyncDb.Start, state.LastErrorAt);
        Assert.Null(state.LastPullAt);
        Assert.Null(state.ClockOffsetMilliseconds);
    }

    [Fact]
    public async Task NotConnectedSendsNothing()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Stopped, result.Outcome);
        Assert.Empty(harness.Api.Calls);
        Assert.Empty(db.Records());
    }

    [Theory]
    [InlineData(ManagerSyncErrorKind.Disconnected, ManagerSyncErrorMessages.Disconnected, ManagerSyncConnectionStatus.Disconnected)]
    [InlineData(ManagerSyncErrorKind.Disabled, ManagerSyncErrorMessages.Disabled, ManagerSyncConnectionStatus.Disabled)]
    [InlineData(ManagerSyncErrorKind.NotAuthorizedForInstallation, ManagerSyncErrorMessages.NotAuthorizedForInstallation, ManagerSyncConnectionStatus.ReconnectRequired)]
    public async Task ForbiddenInstallationStopsWithTheReason(ManagerSyncErrorKind kind, string message, ManagerSyncConnectionStatus expected)
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.OnHeartbeat = () => FakeManagerApi.Fail<ManagerSyncHeartbeatResult>(kind, 403, message);
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Stopped, result.Outcome);
        Assert.DoesNotContain("session", harness.Api.Calls);
        var state = await harness.StateAsync();
        Assert.Equal(expected, state.ConnectionStatus);
        Assert.Contains(message, state.LastError);
        Assert.Null(state.NextAttemptAt);
    }

    [Fact]
    public async Task DisabledInstallationReadFromCurrentStops()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.OnCurrent = () => ManagerSyncResult<ManagerSyncInstallation>.Success(
            harness.Api.Installation(ManagerSyncTestEngine.Context, ManagerSyncInstallationStatus.Disabled, enabled: false), 200);
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Stopped, result.Outcome);
        Assert.Equal(ManagerSyncConnectionStatus.Disabled, (await harness.StateAsync()).ConnectionStatus);
        Assert.Empty(harness.Directives.Processed);
    }

    [Fact]
    public async Task RevokedSignInStopsAsReconnectRequired()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);
        harness.Tokens.Failure = FakeManagerTokens.Revoked();
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Stopped, result.Outcome);
        Assert.Empty(harness.Api.Calls);
        var state = await harness.StateAsync();
        Assert.Equal(ManagerSyncConnectionStatus.ReconnectRequired, state.ConnectionStatus);
        Assert.Equal(FakeManagerTokens.Revoked().Message, state.LastError);
    }

    [Fact]
    public async Task TokenServerFailureBacksOffWithoutMarkingRevoked()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        harness.Tokens.Failure = new ManagerSyncTokenException(ManagerSyncErrorKind.ServerFailure, "Manager could not refresh the sign-in: Manager failed with HTTP 500; sync will retry later.");
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Failed, result.Outcome);
        Assert.Equal(ManagerSyncConnectionStatus.Error, (await harness.StateAsync()).ConnectionStatus);
    }

    [Fact]
    public async Task UnauthorizedHeartbeatRefreshesOnceAndRetries()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        var first = true;
        harness.Api.OnHeartbeat = () =>
        {
            if (!first)
            {
                return null;
            }

            first = false;
            return FakeManagerApi.Fail<ManagerSyncHeartbeatResult>(ManagerSyncErrorKind.Unauthenticated, 401, "Manager did not accept the access token.");
        };
        await harness.ConnectAsync();

        var result = await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, harness.Tokens.Refreshes);
        Assert.Equal(2, harness.Api.Heartbeats.Count);
        Assert.Equal("access-token-2", harness.Api.Contexts[^1].AccessToken);
    }

    [Fact]
    public async Task DisconnectDuringACycleIsNotOverwritten()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        harness.Api.OnHeartbeat = () =>
        {
            harness.States.UpdateAsync(s => s.ConnectionStatus = ManagerSyncConnectionStatus.NotConnected).GetAwaiter().GetResult();
            return null;
        };

        await harness.RunAsync();

        Assert.Equal(ManagerSyncConnectionStatus.NotConnected, (await harness.StateAsync()).ConnectionStatus);
    }
}
