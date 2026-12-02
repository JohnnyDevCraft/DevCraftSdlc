using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests;

public class ShellAgentLauncherLoggingTests
{
    private static async Task<RecordingServiceLog> RunAsync(TestDirectory directory, string executable, string arguments)
    {
        var log = new RecordingServiceLog();
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/sh"), log: log);
        var prompt = directory.File("p.md");
        File.WriteAllText(prompt, "hello prompt");
        var exited = new TaskCompletionSource();
        launcher.Exited += _ => exited.TrySetResult();
        var system = new AgentSystem { Name = "Test", Executable = executable, Arguments = arguments };

        launcher.Start(new AgentLaunch(Guid.NewGuid(), system, "", null, directory.Path, prompt, directory.File("run.log")));
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(20));
        return log;
    }

    [Fact]
    public async Task Headless_ExitZero_LogsInformationWithPathAndOutput()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var log = await RunAsync(directory, "cat", "");

        var entry = Assert.Single(log.Entries, e => e.Agent is not null);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(0, entry.Agent!.ExitCode);
        Assert.False(string.IsNullOrEmpty(entry.Agent.ChildPath));
        Assert.Contains("hello prompt", entry.Agent.Output);
        Assert.Equal(directory.File("run.log"), entry.Agent.RunLog);
    }

    [Fact]
    public async Task Headless_NonZeroExit_LogsErrorWithExitCodeAndOutput()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var log = await RunAsync(directory, "sh", "-c 'echo oops >&2; exit 3'");

        var entry = Assert.Single(log.Entries, e => e.Agent is not null);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(3, entry.Agent!.ExitCode);
        Assert.Contains("oops", entry.Agent.Output);
        Assert.DoesNotContain("DEVCRAFT_PATH", entry.Agent.Output);
    }

    [Fact]
    public void Headless_ShellCannotStart_LogsErrorAndThrows()
    {
        using var directory = new TestDirectory();
        var log = new RecordingServiceLog();
        var launcher = new ShellAgentLauncher(new OperatorShell(directory.File("no-such-shell")), log: log);
        var prompt = directory.File("p.md");
        File.WriteAllText(prompt, "x");

        Assert.ThrowsAny<Exception>(() => launcher.Start(new AgentLaunch(Guid.NewGuid(), new AgentSystem { Name = "T", Executable = "cat" }, "", null, directory.Path, prompt, directory.File("run.log"))));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Exception is not null);
    }
}
