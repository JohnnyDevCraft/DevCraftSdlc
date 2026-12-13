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

    /// <summary>
    /// PowerShell 7 reports 1 for any failing native command at the end of <c>-Command</c>, not its own code, so on Windows
    /// only "not zero" is certain; that is all the decision needs.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheExitCodeAndTheOutputAreRecorded(bool fails)
    {
        var runner = Runner(RealShell());
        var command = !fails ? "echo hello" : OperatingSystem.IsWindows() ? "cmd /c \"echo hello&& exit 3\"" : "echo hello && exit 3";

        var row = await Finish(runner, runner.Start(_run.Id, ValidationCommandKind.Build, command));

        Assert.Equal(ValidationCommandResult.Exited, row.Result);
        if (!fails)
        {
            Assert.Equal(0, row.ExitCode);
        }
        else if (OperatingSystem.IsWindows())
        {
            Assert.NotEqual(0, row.ExitCode);
        }
        else
        {
            Assert.Equal(3, row.ExitCode);
        }

        Assert.Contains("hello", File.ReadAllText(row.LogPath!));
        Assert.False(runner.IsRunning(_run.Id));
    }

    [Fact]
    public async Task ACanceledCommandKeepsItsOutput()
    {
        var runner = Runner(RealShell());
        var started = runner.Start(_run.Id, ValidationCommandKind.Test, OperatingSystem.IsWindows() ? "echo before && Start-Sleep 60" : "echo before && sleep 60");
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

        File.WriteAllText(Path.Combine(_h.Directory.Path, "leave-running.sh"), "sleep 25 &\necho done\n");
        var row = await Finish(runner, runner.Start(_run.Id, ValidationCommandKind.Build, "sh ./leave-running.sh"));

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

    /// <summary>
    /// Code Review finding 1, with a real shell: the piped command recorded exit code 0 although its tests failed. It is now
    /// refused before it runs, and the run stays open so the agent can submit it bare.
    /// </summary>
    [Fact]
    public void APipedCommandIsRefusedBeforeItRuns()
    {
        var runner = Runner(RealShell());

        var started = runner.Start(_run.Id, ValidationCommandKind.Test, "(echo '3 tests failed'; exit 1) 2>&1 | tail -20");

        Assert.Null(started.Id);
        Assert.Contains("exit code", started.Error);
        Assert.False(runner.IsRunning(_run.Id));
        using var db = _h.Directory.CreateContext();
        Assert.Empty(db.ValidationCommands.Where(c => c.RunId == _run.Id));
        Assert.Null(db.AgentRuns.Single(r => r.Id == _run.Id).EndedAt);
    }

    /// <summary>
    /// Code Review nit 7: the end is saved a moment before the run leaves the running list. A next command submitted right
    /// after the first one was seen ending is accepted, not refused as "still running".
    /// </summary>
    [Fact]
    public async Task TheNextCommandIsAcceptedRightAfterTheFirstEnded()
    {
        var saved = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var runner = Runner(new ScriptedCommands());
        runner.AfterSave = async () => { saved.TrySetResult(); await release.Task; };
        var first = runner.Start(_run.Id, ValidationCommandKind.Build, "a");
        await saved.Task;

        var next = Task.Run(() => runner.Start(_run.Id, ValidationCommandKind.Test, "b"));
        await Task.Delay(200);
        release.SetResult();

        Assert.Null((await next).Error);
        Assert.NotNull(first.Id);
    }

    /// <summary>
    /// Security Review finding 3: a failing test may print a secret, so the log folders are 0700 and each log is 0600 whatever
    /// the umask, as the runs folder already is.
    /// </summary>
    [Fact]
    public async Task TheLogsCanBeReadByTheOperatorOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Unix file modes only.
        }

        var runner = Runner(RealShell());

        var row = await Finish(runner, runner.Start(_run.Id, ValidationCommandKind.Test, "echo secret"));

        Assert.Equal(PrivateFolderTests.OwnerOnly, File.GetUnixFileMode(_h.Options.ValidationLogFolder));
        Assert.Equal(PrivateFolderTests.OwnerOnly, File.GetUnixFileMode(Path.GetDirectoryName(row.LogPath)!));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(row.LogPath!));
    }
}
