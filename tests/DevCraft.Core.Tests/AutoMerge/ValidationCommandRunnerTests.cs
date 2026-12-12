using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-507 (WI-145 R34, A8): DevCraft runs the command and records the result, whatever the agent says.</summary>
public sealed class ValidationCommandRunnerTests : IDisposable
{
    private readonly EngineHarness _h = new();
    private readonly AgentRun _run;

    public ValidationCommandRunnerTests()
    {
        var feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        _run = new AgentRun
        {
            Kind = AgentRunKind.BuildTest, FeatureId = feature.Id, StartedAt = _h.Clock.UtcNow,
            Payload = new ValidationPayload("b", "h", "main", "c", "t", _h.Directory.Path, _h.Directory.Path, "h").ToJson(),
        };
        _h.Context.AgentRuns.Add(_run);
        _h.Context.SaveChanges();
    }

    public void Dispose() => _h.Dispose();

    private static OperatorShell RealShell() => new(OperatingSystem.IsWindows() ? null : "/bin/bash");

    private ValidationCommandRunner Runner(IShellRunner shell) => new(shell, _h.Directory.CreateContext, _h.Options, SystemClock.Instance);

    private async Task<ValidationCommand> Finish(ValidationCommandRunner runner, ValidationCommandStart started)
    {
        Assert.Null(started.Error);
        await runner.WaitAsync(_run.Id, started.Id!.Value, TimeSpan.FromSeconds(60), CancellationToken.None);
        using var db = _h.Directory.CreateContext();
        return db.ValidationCommands.Single(c => c.Id == started.Id);
    }

    [Theory]
    [InlineData("echo hello", 0)]
    [InlineData("echo hello; exit 3", 3)]
    public async Task TheExitCodeAndTheOutputAreRecorded(string command, int exitCode)
    {
        var runner = Runner(RealShell());

        var row = await Finish(runner, runner.Start(_run.Id, ValidationCommandKind.Build, command));

        Assert.Equal((exitCode, ValidationCommandResult.Exited), (row.ExitCode, row.Result));
        Assert.Contains("hello", File.ReadAllText(row.LogPath!));
        Assert.False(runner.IsRunning(_run.Id));
    }

    [Fact]
    public async Task ACanceledCommandKeepsItsOutput()
    {
        var runner = Runner(RealShell());
        var started = runner.Start(_run.Id, ValidationCommandKind.Test, OperatingSystem.IsWindows() ? "echo before; Start-Sleep 60" : "echo before; sleep 60");
        var log = Path.Combine(_h.Options.ValidationLogFolder, _run.Id.ToString("N"), $"{started.Id:N}.log");
        for (var i = 0; i < 300 && !(File.Exists(log) && new FileInfo(log).Length > 0 && Read(log).Contains("before")); i++)
        {
            await Task.Delay(100);
        }

        runner.Cancel(_run.Id, timedOut: true);
        var row = await Finish(runner, started);

        Assert.Equal((null, ValidationCommandResult.TimedOut), (row.ExitCode, row.Result));
        Assert.Contains("before", Read(log));
    }

    private static string Read(string file)
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task AProcessLeftRunningDoesNotHoldUpTheResult()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // "&" detaches only in a Unix shell.
        }

        var runner = Runner(RealShell());
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var row = await Finish(runner, runner.Start(_run.Id, ValidationCommandKind.Build, "sleep 25 & echo done"));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"It took {watch.Elapsed}.");
        Assert.Equal(0, row.ExitCode);
        Assert.Contains("done", File.ReadAllText(row.LogPath!));
    }

    [Fact]
    public async Task OnlyOneCommandRunsAtATime()
    {
        var gate = new TaskCompletionSource<ShellResult>();
        var runner = Runner(new ScriptedCommands { Answer = (_, _, _) => gate.Task });
        var first = runner.Start(_run.Id, ValidationCommandKind.Build, "a");

        Assert.Contains("still running", runner.Start(_run.Id, ValidationCommandKind.Test, "b").Error);
        Assert.Contains("still running", new AgentRunReporter(_h.Context, _h.Clock).CompleteValidation(_run.Id, "finished", "Done.", null, null).Error);

        gate.SetResult(new ShellResult(0, "", ""));
        await Finish(runner, first);
        await Finish(runner, runner.Start(_run.Id, ValidationCommandKind.Test, "b"));
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("reported")]
    [InlineData("ended")]
    [InlineData("stopping")]
    public void AnotherOrAnEndedRunIsRefused(string why)
    {
        switch (why)
        {
            case "kind": _run.Kind = AgentRunKind.Review; break;
            case "reported": _run.Reported = true; break;
            case "ended": _run.EndedAt = _h.Clock.UtcNow; break;
            case "stopping": _run.StopRequestedAt = _h.Clock.UtcNow; break;
        }

        _h.Context.SaveChanges();
        var shell = new ScriptedCommands();
        var runner = Runner(shell);

        Assert.NotNull(runner.Start(_run.Id, ValidationCommandKind.Build, "x").Error);
        Assert.NotNull(runner.Start(Guid.NewGuid(), ValidationCommandKind.Build, "x").Error);
        Assert.Empty(shell.Ran);
        Assert.False(runner.IsRunning(_run.Id));
    }
}
