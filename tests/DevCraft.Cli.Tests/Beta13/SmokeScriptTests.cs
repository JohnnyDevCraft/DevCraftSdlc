using System.Diagnostics;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// The terminal smoke script checks itself without opening a window or starting anything (TASK-071, TEST-072), and
/// refuses to run against the installed service. Unix only: the script is bash.
/// </summary>
public sealed class SmokeScriptTests
{
    private static (int ExitCode, string Output) Run(params string[] arguments)
    {
        ProcessStartInfo info = new("bash") { WorkingDirectory = RepoFiles.Root(), RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add("scripts/smoke-terminals.sh");
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(30_000), "the smoke script did not finish");
        return (process.ExitCode, output.Result + error.Result);
    }

    [Fact]
    public void Check_ListsEveryCase_AndStartsNothing()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (exitCode, output) = Run("--check");

        Assert.Contains("Prerequisites:", output);
        for (var n = 1; n <= 8; n++)
        {
            Assert.Contains($"  {n}. ", output);
        }

        Assert.Contains("service stop: both windows close", output);
        Assert.Equal(output.Contains("Prerequisites: all present", StringComparison.Ordinal) ? 0 : 1, exitCode);
        Assert.DoesNotContain("Smoke data folder", output);
    }

    [Theory]
    [InlineData("--allow-live")]
    [InlineData("--port", "5517")]
    [InlineData("--case", "9")]
    [InlineData("--bogus")]
    public void RefusesLiveTargetsAndBadArguments(params string[] arguments)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (exitCode, _) = Run(arguments);

        Assert.Equal(2, exitCode);
    }
}
