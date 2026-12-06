using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>
/// Service stop and restart reconcile (Spec R6.1, R6.4, R5.6): stopping the service stops every owned session and
/// releases its run without blocking anything; a restart settles what a crash left behind; nothing DevCraft does not own
/// is ever signalled.
/// </summary>
public class ServiceStopTests
{
    private static async Task<List<(Feature Feature, AgentRun Run, SessionIdentity Identity)>> RunningAsync(EngineHarness h, int count)
    {
        h.AddAgent(FeatureStatus.Discovery);
        h.AddAgent(FeatureStatus.Clarification);
        for (var i = 0; i < count; i++)
        {
            h.AddFeature(FeatureStatus.Discovery, AutomationLevel.Full);
        }

        await h.Engine().TickAsync();
        return h.Context.AgentRuns.ToList()
            .Select(r => (h.Context.Features.Single(f => f.Id == r.FeatureId), r, h.Launcher.Identities.Single(i => i.RunId == r.Id)))
            .ToList();
    }

    private static AgentRun Reload(EngineHarness h, Guid id)
    {
        var run = h.Context.AgentRuns.Single(r => r.Id == id);
        h.Context.Entry(run).Reload();
        return run;
    }

    [Fact]
    public async Task ServiceStop_StopsOwnedSessions_ReleasesRuns_BlocksNewLaunches()
    {
        using var h = new EngineHarness(maxAgents: 3);
        var runs = await RunningAsync(h, 3);
        var (reportedFeature, reported, _) = runs[0];
        var stubborn = runs[1].Identity;
        h.Launcher.IgnoreStop.Add(stubborn.LeaderPid);
        h.Launcher.IgnoreStop.Add(runs[0].Identity.LeaderPid);
        Assert.True(new AgentRunReporter(h.Context, h.Clock).Complete(reported.Id, "done").Ok);
        h.Launcher.Alive.Remove(runs[0].Identity.LeaderPid);

        h.Engine().StopForShutdown();

        foreach (var (_, _, identity) in runs)
        {
            Assert.Contains(identity, h.Launcher.CallsOf("RequestStop"));
            Assert.Contains(identity, h.Launcher.CallsOf("CloseWindow"));
        }

        Assert.Equal([stubborn], h.Launcher.CallsOf("ForceStop"));
        Assert.Equal(AgentRunOutcome.Completed, Reload(h, reported.Id).Outcome);
        foreach (var (feature, run, _) in runs.Skip(1))
        {
            var closed = Reload(h, run.Id);
            Assert.Equal(AgentRunOutcome.Released, closed.Outcome);
            Assert.Equal(AgentRunEndReason.ServiceStop, closed.EndReason);
            Assert.NotEqual(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
            Assert.Contains(h.Context.FeatureLogs.ToList(), l => l.FeatureId == feature.Id && l.Content == RunMessages.ServiceStopped);
        }

        // Nothing starts afterwards: not the loop, not the operator.
        var before = h.Launcher.Launches.Count;
        h.Context.Features.Single(f => f.Id == reportedFeature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();
        Assert.Equal(before, h.Launcher.Launches.Count);
        Assert.False(h.Engine().StartImport(Guid.NewGuid(), "x").Ok);
        h.Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "opus", null);
        h.Context.SALogEntries.Add(new SALogEntry { Contents = "note", LogDate = h.Clock.UtcNow });
        h.Context.SaveChanges();
        var summary = h.Engine().StartSummary(SummaryType.Weekly, Configuration.SituationSettings.Weeks, null);
        Assert.Equal(SummaryStartStatus.Failed, summary.Status);
        Assert.Equal(RunMessages.Stopping, summary.Error);
        Assert.Equal(before, h.Launcher.Launches.Count);
    }

    [Fact]
    public async Task ServiceStop_WithShortenedGrace_ForcesWithinTheGraceItWasGiven()
    {
        using var h = new EngineHarness(maxAgents: 4);
        h.Options.StopGrace = TimeSpan.FromSeconds(10);
        var runs = await RunningAsync(h, 4);
        foreach (var (_, _, identity) in runs)
        {
            h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        }

        var started = h.Clock.UtcNow;

        h.Engine().StopForShutdown(TimeSpan.FromSeconds(2));

        Assert.True(h.Clock.UtcNow - started <= TimeSpan.FromSeconds(3), $"waited {h.Clock.UtcNow - started}");
        Assert.Equal(runs.Select(r => r.Identity).ToHashSet(), h.Launcher.CallsOf("ForceStop").ToHashSet());
        foreach (var (_, run, _) in runs)
        {
            Assert.Equal(AgentRunOutcome.Released, Reload(h, run.Id).Outcome);
        }
    }

    [Fact]
    public async Task ServiceStop_ForcesAndClosesSessionsInParallel()
    {
        // Code review (round 2) nit 4: on macOS each force and window close takes seconds, so one after another the force
        // reserve covered only about five sessions. Every session is forced and its window closed at the same time.
        using var h = new EngineHarness(maxAgents: 4);
        var runs = await RunningAsync(h, 4);
        foreach (var (_, _, identity) in runs)
        {
            h.Launcher.IgnoreStop.Add(identity.LeaderPid);
        }

        using var forcing = new CountdownEvent(runs.Count);
        using var closing = new CountdownEvent(runs.Count);
        var allForcedTogether = true;
        var allClosedTogether = true;
        h.Launcher.OnForceStop = _ =>
        {
            forcing.Signal();
            allForcedTogether &= forcing.Wait(TimeSpan.FromSeconds(5));
        };
        h.Launcher.OnCloseWindow = _ =>
        {
            closing.Signal();
            allClosedTogether &= closing.Wait(TimeSpan.FromSeconds(5));
        };

        h.Engine().StopForShutdown(TimeSpan.FromSeconds(1));

        Assert.True(allForcedTogether, "the forced stops ran one after another");
        Assert.True(allClosedTogether, "the window closes ran one after another");
        foreach (var (_, run, identity) in runs)
        {
            Assert.Equal(["RequestStop", "ForceStop", "CloseWindow"],
                h.Launcher.Calls.Where(c => c.Identity == identity && c.Call != "Release").Select(c => c.Call));
            var closed = Reload(h, run.Id);
            Assert.Equal(AgentRunOutcome.Released, closed.Outcome);
            Assert.NotNull(closed.StopForcedAt);
        }
    }

    [Fact]
    public async Task ServiceStop_LeavesAssistAndUnownedAlone()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        // An AI Assistance window (beta.12 script, never recorded) and an unrelated process of the same user.
        table.Add(7000, 1, 7000, DateTime.UtcNow.AddMinutes(-5));
        table.Add(7001, 7000, 7000, DateTime.UtcNow.AddMinutes(-5));
        table.Add(7100, 1, 7100, DateTime.UtcNow.AddHours(-1));
        var sessions = new UnixSessionControl(directory.Path, table, TimeSpan.FromSeconds(1), sleep: _ => { });
        using var h = new EngineHarness();
        var engine = new AutomationEngine(h.Context, h.Options, h.Clock, h.Launcher, sessions, h.Git,
            new PullRequestService(h.Shell), new AgentPromptBuilder(h.Options), h.Log);

        engine.StopForShutdown();
        await engine.TickAsync(startup: true);

        Assert.Empty(h.Context.AgentRuns);
        Assert.Empty(table.Signals);
    }

    public enum StartupState
    {
        LiveUnreported,
        Reported,
        LeaderGone,
        CrashMidStop,
    }

    [Theory]
    [InlineData(StartupState.LiveUnreported, AgentRunOutcome.Released, AgentRunEndReason.Restart)]
    [InlineData(StartupState.Reported, AgentRunOutcome.Completed, AgentRunEndReason.Report)]
    [InlineData(StartupState.LeaderGone, AgentRunOutcome.Released, AgentRunEndReason.Restart)]
    [InlineData(StartupState.CrashMidStop, AgentRunOutcome.TimedOut, AgentRunEndReason.Timeout)]
    public async Task RestartReconcile_Table(StartupState state, AgentRunOutcome outcome, AgentRunEndReason reason)
    {
        using var h = new EngineHarness();
        var (feature, run, identity) = (await RunningAsync(h, 1)).Single();
        switch (state)
        {
            case StartupState.Reported:
                new AgentRunReporter(h.Context, h.Clock).Complete(run.Id, "done");
                break;
            case StartupState.LeaderGone:
                h.Launcher.Alive.Remove(identity.LeaderPid);
                h.Launcher.Stragglers[identity.LeaderPid] = [9100];
                break;
            case StartupState.CrashMidStop:
                h.Clock.Advance(h.Options.AgentTimeout + TimeSpan.FromMinutes(1));
                h.Launcher.IgnoreStop.Add(identity.LeaderPid);
                await h.Engine().TickAsync();
                break;
        }

        // The service restarts: a fresh engine on the same database.
        await h.Engine().TickAsync(startup: true);

        var closed = Reload(h, run.Id);
        Assert.Equal(outcome, closed.Outcome);
        Assert.Equal(reason, closed.EndReason);
        if (state == StartupState.LeaderGone)
        {
            Assert.Equal([identity], h.Launcher.CallsOf("ForceStop"));
            Assert.Empty(h.Launcher.CallsOf("RequestStop"));
        }
        else
        {
            Assert.Contains(identity, h.Launcher.CallsOf("RequestStop"));
            Assert.Contains(identity, h.Launcher.CallsOf("CloseWindow"));
        }

        if (outcome == AgentRunOutcome.Released)
        {
            Assert.NotEqual(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
            // A fresh run starts for the released Feature under the stage rules, on the same startup tick.
            Assert.Equal(2, h.Context.AgentRuns.Count(r => r.FeatureId == feature.Id));
        }
    }

    [Fact]
    public async Task RestartReconcile_ReusedPid_IsLeftAlone()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        var sessions = new UnixSessionControl(directory.Path, table, TimeSpan.FromSeconds(1), sleep: _ => { });
        using var h = new EngineHarness();
        h.AddAgent(FeatureStatus.Discovery);
        var feature = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.None);
        var run = new AgentRun
        {
            Kind = AgentRunKind.StepAgent, FeatureId = feature.Id, Status = FeatureStatus.Discovery, StartedAt = h.Clock.UtcNow,
            Interactive = true, Attended = true, ProcessId = 4242, ProcessStartedAt = h.Clock.UtcNow.AddSeconds(-30), SessionId = 4242, TerminalId = "gnome-terminal",
        };
        h.Context.AgentRuns.Add(run);
        h.Context.SaveChanges();
        // After the restart PID 4242 belongs to someone else: another start time, another session, no token.
        table.Add(4242, 1, 777, h.Clock.UtcNow.AddMinutes(10));
        var engine = new AutomationEngine(h.Context, h.Options, h.Clock, h.Launcher, sessions, h.Git,
            new PullRequestService(h.Shell), new AgentPromptBuilder(h.Options), h.Log);

        await engine.TickAsync(startup: true);

        Assert.Empty(table.Signals);
        Assert.Equal(AgentRunOutcome.Released, Reload(h, run.Id).Outcome);
    }

    [Fact]
    public async Task RestartReconcile_LegacyLiveRun_IsKeptAndNeverSignalled()
    {
        using var h = new EngineHarness();
        h.AddAgent(FeatureStatus.Discovery);
        h.AddAgent(FeatureStatus.Clarification);
        var live = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.None);
        var other = h.AddFeature(FeatureStatus.Discovery, AutomationLevel.None);
        AgentRun Legacy(Feature feature, int pid)
        {
            var run = new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = feature.Id, Status = FeatureStatus.Discovery, StartedAt = h.Clock.UtcNow, Interactive = true, Attended = true, ProcessId = pid };
            h.Context.AgentRuns.Add(run);
            h.Context.Features.Single(f => f.Id == feature.Id).IsActive = true;
            h.Context.SaveChanges();
            h.Launcher.Alive.Add(pid);
            return run;
        }

        var kept = Legacy(live, 3001);
        var released = Legacy(other, 3002);
        h.Launcher.LegacyScripts[3001] = kept.Id;
        h.Launcher.LegacyScripts[3002] = Guid.NewGuid(); // PID alive, but running something else now

        await h.Engine().TickAsync(startup: true);
        await h.Engine().TickAsync();

        Assert.Null(Reload(h, kept.Id).EndedAt);
        Assert.Equal(AgentRunOutcome.Released, Reload(h, released.Id).Outcome);
        Assert.DoesNotContain(h.Launcher.Calls, c => c.Identity.LeaderPid is 3001 or 3002);
        Assert.Single(h.Context.AgentRuns.Where(r => r.FeatureId == live.Id).ToList());

        Assert.True(new AgentRunReporter(h.Context, h.Clock).Complete(kept.Id, "done").Ok);
        await h.Engine().TickAsync();

        Assert.Equal(AgentRunOutcome.Completed, Reload(h, kept.Id).Outcome);
        Assert.DoesNotContain(h.Launcher.CallsOf("CloseWindow"), i => i.RunId == kept.Id);
        Assert.Equal(FeatureStatus.Clarification, h.Context.Features.Single(f => f.Id == live.Id).Status);
    }

    [Fact]
    public async Task ServiceStop_ClosesLingeringFailedWindows()
    {
        using var h = new EngineHarness(maxAgents: 3);
        var runs = await RunningAsync(h, 3);
        var (recent, old, gone) = (runs[0], runs[1], runs[2]);
        foreach (var (_, _, identity) in runs)
        {
            h.Launcher.Exited.Add(identity.LeaderPid); // the agent exited; the script waits at its review prompt
        }

        await h.Engine().TickAsync();
        Assert.All(runs, r => Assert.Equal(AgentRunOutcome.Failed, Reload(h, r.Run.Id).Outcome));
        // "old" failed longer ago than the review prompt waits; "gone" has no live script any more.
        Reload(h, old.Run.Id).EndedAt = h.Clock.UtcNow - TerminalScripts.ReviewWait - TimeSpan.FromMinutes(5);
        h.Context.SaveChanges();
        h.Launcher.Alive.Remove(gone.Identity.LeaderPid);
        h.Clock.Advance(TimeSpan.FromMinutes(2));

        h.Engine().StopForShutdown();

        Assert.Equal([recent.Identity], h.Launcher.CallsOf("StopLeader"));
        Assert.Equal([recent.Identity], h.Launcher.CallsOf("CloseWindow"));
    }

    [Fact]
    public async Task Startup_ClosesLingeringFailedWindows()
    {
        using var h = new EngineHarness();
        var (_, run, identity) = (await RunningAsync(h, 1)).Single();
        h.Launcher.Exited.Add(identity.LeaderPid);
        await h.Engine().TickAsync();
        Assert.Equal(AgentRunOutcome.Failed, Reload(h, run.Id).Outcome);
        h.Clock.Advance(TimeSpan.FromMinutes(2));

        await h.Engine().TickAsync(startup: true);

        Assert.Equal([identity], h.Launcher.CallsOf("StopLeader"));
    }
}
