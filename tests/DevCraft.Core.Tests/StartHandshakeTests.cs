using System.Diagnostics;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>
/// The start handshake (Spec R5.7, Analysis A5): the agent starts only after DevCraft has saved the session's identity,
/// and a window DevCraft gave up on never starts an agent nobody tracks.
/// </summary>
public class StartHandshakeTests
{
    [Fact]
    public async Task Engine_PersistsIdentity_BeforeRelease()
    {
        using var h = new EngineHarness();
        h.AddAgent(FeatureStatus.Research);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        int? storedPid = null;
        DateTime? storedStart = null;
        h.Launcher.OnRelease = identity =>
        {
            // Read through a second context: only what was saved is visible.
            using var other = h.Directory.CreateContext();
            var run = other.AgentRuns.Single(r => r.Id == identity.RunId);
            storedPid = run.ProcessId;
            storedStart = run.ProcessStartedAt;
        };

        await h.Engine().TickAsync();

        var identity = Assert.Single(h.Launcher.CallsOf("Release"));
        Assert.Equal(identity.LeaderPid, storedPid);
        Assert.Equal(identity.LeaderStartedAt, storedStart);
    }

    [Fact]
    public async Task Engine_ReleaseFails_AbortsTheScript_AndFailsTheRun()
    {
        using var h = new EngineHarness();
        h.AddAgent(FeatureStatus.Research);
        h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        h.Launcher.FailRelease = new IOException("disk full");

        await h.Engine().TickAsync();

        Assert.Single(h.Launcher.CallsOf("Abort"));
        var run = h.Context.AgentRuns.Single();
        Assert.Equal(AgentRunOutcome.Failed, run.Outcome);
        Assert.Equal(AgentRunEndReason.LaunchFailed, run.EndReason);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single().Status);
        Assert.False(h.Context.Features.Single().IsActive);
    }

    [Theory]
    [InlineData("abort")]
    [InlineData("timeout")]
    [InlineData("go")]
    public void UnixScript_StartsTheAgent_OnlyAfterGo(string signal)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var runId = Guid.NewGuid();
        var markers = SessionMarkers.For(directory.Path, runId);
        var ran = directory.File("ran");
        var agent = directory.File("agent.sh");
        File.WriteAllText(agent, $"#!/bin/sh\ntouch '{ran}'\n");
        File.SetUnixFileMode(agent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var shell = new OperatorShell("/bin/sh", windows: false);
        var script = directory.File("s.sh");
        File.WriteAllText(script, TerminalScripts.UnixTracked(shell, shell.Quote(agent), directory.Path, markers, runId, "t",
            startWait: TimeSpan.FromSeconds(1), reviewWait: TimeSpan.FromSeconds(1)));
        var info = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
        info.ArgumentList.Add(script);
        using var process = Process.Start(info)!;
        process.BeginOutputReadLine();
        try
        {
            if (signal == "abort")
            {
                File.WriteAllText(markers.Abort, "");
            }
            else if (signal == "go")
            {
                File.WriteAllText(markers.Go, "");
            }

            Assert.True(process.WaitForExit(10000));
            Assert.Equal(signal == "go", File.Exists(ran));
            if (signal != "go")
            {
                Assert.Equal(0, process.ExitCode);
                Assert.False(File.Exists(markers.Exit));
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }
}
