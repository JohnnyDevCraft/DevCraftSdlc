using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

public class OperatorShellTests
{
    [Fact]
    public void Arguments_Unix_UseLoginInteractiveShell()
    {
        var shell = new OperatorShell("/bin/zsh", windows: false);

        Assert.Equal(["-l", "-i", "-c", "gh pr list"], shell.Arguments("gh pr list"));
        Assert.Equal("/bin/zsh", shell.Executable);
    }

    [Fact]
    public void Arguments_Windows_LoadProfile()
    {
        var shell = new OperatorShell("pwsh", windows: true);

        var arguments = shell.Arguments("gh pr list");

        Assert.DoesNotContain("-NoProfile", arguments);
        Assert.Equal("gh pr list", arguments[^1]);
    }

    [Theory]
    [InlineData(false, "it's", "'it'\\''s'")]
    [InlineData(true, "it's", "'it''s'")]
    [InlineData(true, "x\u2019; Start-Process calc; \u2019", "'x\u2019\u2019; Start-Process calc; \u2019\u2019'")]
    [InlineData(true, "\u2018\u201A\u201B", "'\u2018\u2018\u201A\u201A\u201B\u201B'")]
    [InlineData(false, "x\u2019y", "'x\u2019y'")]
    public void Quote_EscapesSingleQuotes(bool windows, string value, string expected)
    {
        Assert.Equal(expected, new OperatorShell("sh", windows).Quote(value));
    }

    [Fact]
    public async Task RunAsync_RealShell_CapturesOutput()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var result = await new OperatorShell("/bin/sh", windows: false).RunAsync("echo hello", directory.Path);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("hello", result.Output);
    }

    [Fact]
    public async Task RunAsync_Cancelled_KillsProcessTree()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var pidFile = Path.Combine(directory.Path, "child.pid");
        using var cancel = new CancellationTokenSource();
        var run = new OperatorShell("/bin/sh", windows: false).RunAsync("sleep 30 & echo $! > child.pid; wait", directory.Path, cancel.Token);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!(File.Exists(pidFile) && File.ReadAllText(pidFile).Trim().Length > 0) && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(50);
        }

        var childId = int.Parse(File.ReadAllText(pidFile).Trim());
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(Exited(childId), "The agent's child process kept running after cancellation.");
    }

    private static bool Exited(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
