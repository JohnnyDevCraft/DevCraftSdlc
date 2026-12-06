using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>The supervisor scripts of tracked runs (Spec R5.5, R5.7, R8.1) and the unchanged AI Assistance script (R5.6).</summary>
public class TerminalScriptsTests
{
    private static readonly OperatorShell Zsh = new("/bin/zsh", windows: false);
    private static readonly Guid RunId = Guid.Parse("0a1b2c3d-0000-4000-8000-000000000001");

    private static SessionMarkers Markers(string folder = "/data/runs") => new(folder.TrimEnd('/') + "/" + RunId.ToString("N"));

    [Fact]
    public void UnixTracked_Script()
    {
        var markers = Markers();

        var script = TerminalScripts.UnixTracked(Zsh, "claude 'x'", "/work/repo", markers, RunId, "DevCraft · Login page · Research");

        Assert.StartsWith("#!/bin/sh\n", script);
        Assert.Contains("cd '/work/repo' || exit 1", script);
        Assert.Contains($"DEVCRAFT_RUN_ID='{RunId}'\nexport DEVCRAFT_RUN_ID", script);
        Assert.Contains($"echo $$ > '{markers.Pid}'", script);
        Assert.Contains($"until [ -f '{markers.Go}' ]", script);
        Assert.Contains($"[ -f '{markers.Abort}' ]", script);
        Assert.Contains("Login page · Research", script);
        Assert.Contains("'/bin/zsh' -l -i -c 'claude '\\''x'\\'''", script);
        Assert.Contains($"echo \"$code\" > '{markers.Exit}'", script);
        Assert.Contains($"if [ -f '{markers.Stop}' ]; then exit 0; fi", script);
        Assert.Contains("trap 'kill \"$watcher\" 2>/dev/null; exit 0' TERM HUP", script);
        Assert.DoesNotContain("You can close this window", script);
        // The exit marker is written before the stop check, so every path after the agent records it.
        Assert.True(script.IndexOf(markers.Exit, StringComparison.Ordinal) < script.IndexOf($"if [ -f '{markers.Stop}' ]", StringComparison.Ordinal));
    }

    [Fact]
    public void WindowsTracked_Script()
    {
        var windows = new OperatorShell("pwsh", windows: true);
        var markers = new SessionMarkers(@"C:\data\runs\" + RunId.ToString("N"));

        var script = TerminalScripts.WindowsTracked(windows, @"C:\data\runs\a.agent.ps1", @"C:\work\repo", markers, RunId, "DevCraft · Login · Research");

        Assert.Contains("$Host.UI.RawUI.WindowTitle = 'DevCraft · Login · Research'", script);
        Assert.Contains($"$env:DEVCRAFT_RUN_ID = '{RunId}'", script);
        Assert.Contains($"$PID | Set-Content -LiteralPath '{markers.Pid}'", script);
        Assert.Contains($"while (-not (Test-Path -LiteralPath '{markers.Go}'))", script);
        Assert.Contains($"(Test-Path -LiteralPath '{markers.Abort}')", script);
        Assert.Contains("-NoNewWindow -PassThru", script);
        Assert.Contains($"if (Test-Path -LiteralPath '{markers.Stop}') {{ exit 0 }}", script);
        Assert.Contains($"Set-Content -LiteralPath '{markers.Exit}'", script);
        Assert.DoesNotContain("Read-Host", script);
    }

    [Fact]
    public void WindowsTracked_TypographicQuoteInTitle_StaysInsideTheString()
    {
        var windows = new OperatorShell("pwsh", windows: true);
        var markers = new SessionMarkers(@"C:\data\runs\" + RunId.ToString("N"));

        var script = TerminalScripts.WindowsTracked(windows, @"C:\data\runs\a.agent.ps1", @"C:\work\repo", markers, RunId, "DevCraft · x\u2019; Write-Output pwned; \u2019 · Research");

        Assert.Contains("$Host.UI.RawUI.WindowTitle = 'DevCraft · x\u2019\u2019; Write-Output pwned; \u2019\u2019 · Research'", script);
    }

    [Fact]
    public void UnixTracked_AfterExit_WaitsForDevCraftBeforeSayingTheStepIsUnfinished()
    {
        var markers = Markers();

        var script = TerminalScripts.UnixTracked(Zsh, "claude", "/work/repo", markers, RunId, "t");

        var settle = script.IndexOf($"while [ \"$i\" -lt {TerminalScripts.ExitSettleSeconds} ] && [ ! -f '{markers.Stop}' ]", StringComparison.Ordinal);
        Assert.True(settle > script.IndexOf(markers.Exit, StringComparison.Ordinal));
        Assert.True(settle < script.IndexOf("has not reported", StringComparison.Ordinal));
        Assert.DoesNotContain("without finishing", script);
    }

    [Fact]
    public void WindowsTracked_Stop_TriesAGracefulTaskkillBeforeForcing()
    {
        var windows = new OperatorShell("pwsh", windows: true);
        var markers = new SessionMarkers(@"C:\data\runs\" + RunId.ToString("N"));

        var script = TerminalScripts.WindowsTracked(windows, @"C:\data\runs\a.agent.ps1", @"C:\work\repo", markers, RunId, "t");

        var graceful = script.IndexOf("taskkill.exe /T /PID $agent.Id", StringComparison.Ordinal);
        var forced = script.IndexOf("taskkill.exe /T /F /PID $agent.Id", StringComparison.Ordinal);
        Assert.True(graceful >= 0 && forced > graceful, script);
        Assert.Contains($"$agent.WaitForExit({TerminalScripts.ExitSettleSeconds * 1000})", script);
        Assert.DoesNotContain("without finishing", script);
    }

    [Fact]
    public void MarkerNames_AreSharedConstants()
    {
        var markers = Markers();

        Assert.EndsWith(SessionMarkers.PidExtension, markers.Pid);
        Assert.EndsWith(SessionMarkers.GoExtension, markers.Go);
        Assert.EndsWith(SessionMarkers.AbortExtension, markers.Abort);
        Assert.EndsWith(SessionMarkers.StopExtension, markers.Stop);
        Assert.EndsWith(SessionMarkers.ExitExtension, markers.Exit);
        Assert.Equal(RunId, SessionMarkers.RunIdOf(markers.Exit));
    }

    /// <summary>The AI Assistance script, byte for byte as beta.12 wrote it: no token, no stop handling, window stays open.</summary>
    [Fact]
    public void Assist_Script_Unchanged()
    {
        var script = TerminalScripts.Unix(Zsh, "claude 'x'", "/work/repo", "/data/runs/a.pid", "/data/runs/a.exit");

        Assert.Equal(
            "#!/bin/sh\n" +
            "cd '/work/repo' || exit 1\n" +
            "echo $$ > '/data/runs/a.pid'\n" +
            "printf '\\033]0;DevCraft agent\\007'\n" +
            "'/bin/zsh' -l -i -c 'claude '\\''x'\\'''\n" +
            "code=$?\n" +
            "echo \"$code\" > '/data/runs/a.exit'\n" +
            "echo\n" +
            "echo \"DevCraft: the agent exited ($code). You can close this window.\"\n",
            script);
    }

    // ---- Execution cases: the real Unix script under /bin/sh with a stub agent (Linux and macOS only). ----

    private sealed class ScriptRun : IDisposable
    {
        public ScriptRun(string agentBody, TimeSpan? startWait = null, TimeSpan? reviewWait = null)
        {
            Directory = new TestDirectory();
            Markers = SessionMarkers.For(Directory.Path, RunId);
            Ran = Directory.File("ran");
            var agent = Directory.File("agent.sh");
            File.WriteAllText(agent, $"#!/bin/sh\necho \"$DEVCRAFT_RUN_ID\" > '{Ran}'\n{agentBody}\n");
            File.SetUnixFileMode(agent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var shell = new OperatorShell("/bin/sh", windows: false);
            Script = Directory.File("supervisor.sh");
            // "/bin/sh -l -i -c" stands in for the operator's login shell; -i is harmless without a terminal.
            File.WriteAllText(Script, TerminalScripts.UnixTracked(shell, shell.Quote(agent), Directory.Path, Markers, RunId, "test",
                startWait ?? TimeSpan.FromSeconds(2), reviewWait ?? TimeSpan.FromSeconds(30)));
        }

        public TestDirectory Directory { get; }
        public SessionMarkers Markers { get; }
        public string Ran { get; }
        public string Script { get; }
        public Process? Process { get; private set; }
        public System.Text.StringBuilder Output { get; } = new();

        public Process Start()
        {
            var info = new ProcessStartInfo("/bin/sh") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(Script);
            Process = System.Diagnostics.Process.Start(info)!;
            Process.OutputDataReceived += (_, e) =>
            {
                lock (Output)
                {
                    Output.AppendLine(e.Data);
                }
            };
            Process.BeginOutputReadLine();
            return Process;
        }

        public bool WaitFor(string file, int ms = 5000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < deadline)
            {
                if (File.Exists(file))
                {
                    return true;
                }

                Thread.Sleep(50);
            }

            return false;
        }

        public void Dispose()
        {
            try
            {
                if (Process is { HasExited: false })
                {
                    Process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
            }

            Process?.Dispose();
            Directory.Dispose();
        }
    }

    [Fact]
    public void UnixTracked_StopMarker_ExitsAtOnce_WithExitMarker()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var run = new ScriptRun("sleep 30 & wait");
        var process = run.Start();
        Assert.True(run.WaitFor(run.Markers.Pid));
        File.WriteAllText(run.Markers.Go, "");
        Assert.True(run.WaitFor(run.Ran));
        Assert.Equal(RunId.ToString(), File.ReadAllText(run.Ran).Trim());

        File.WriteAllText(run.Markers.Stop, "");
        // DevCraft TERMs the agent (a session member); the script then sees .stop and exits without a prompt.
        foreach (var child in ChildrenOf(process.Id))
        {
            Process.GetProcessById(child).Kill(entireProcessTree: true);
        }

        Assert.True(process.WaitForExit(5000));
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        Assert.True(File.Exists(run.Markers.Exit));
        lock (run.Output)
        {
            Assert.DoesNotContain("Press Enter", run.Output.ToString());
        }
    }

    [Fact]
    public void UnixTracked_UnexpectedExit_WaitsAtReviewPrompt_UntilStopOrTerm()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var run = new ScriptRun("exit 3");
        var process = run.Start();
        Assert.True(run.WaitFor(run.Markers.Pid));
        File.WriteAllText(run.Markers.Go, "");
        Assert.True(run.WaitFor(run.Markers.Exit));
        Assert.Equal("3", File.ReadAllText(run.Markers.Exit).Trim());

        Assert.False(process.WaitForExit(1500));
        File.WriteAllText(run.Markers.Stop, "");

        Assert.True(process.WaitForExit(5000));
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void UnixTracked_UnexpectedExit_EnterClosesTheWindow()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var run = new ScriptRun("exit 0");
        var process = run.Start();
        Assert.True(run.WaitFor(run.Markers.Pid));
        File.WriteAllText(run.Markers.Go, "");
        Assert.True(run.WaitFor(run.Markers.Exit));

        process.StandardInput.WriteLine();

        // The script first gives DevCraft ExitSettleSeconds to write .stop, then reads the Enter.
        Assert.True(process.WaitForExit((TerminalScripts.ExitSettleSeconds + 5) * 1000));
    }

    [Fact]
    public void UnixTracked_ReviewLimit_ExitsByItself()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var run = new ScriptRun("exit 1", reviewWait: TimeSpan.FromSeconds(1));
        var process = run.Start();
        Assert.True(run.WaitFor(run.Markers.Pid));
        File.WriteAllText(run.Markers.Go, "");

        Assert.True(process.WaitForExit((TerminalScripts.ExitSettleSeconds + 8) * 1000));
        Assert.Equal(0, process.ExitCode);
    }

    private static List<int> ChildrenOf(int pid)
    {
        var children = new List<int>();
        if (!OperatingSystem.IsLinux())
        {
            return children;
        }

        foreach (var folder in Directory.EnumerateDirectories("/proc"))
        {
            if (int.TryParse(Path.GetFileName(folder), out var candidate))
            {
                try
                {
                    var stat = File.ReadAllText(Path.Combine(folder, "stat"));
                    var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
                    if (int.Parse(fields[1]) == pid)
                    {
                        children.Add(candidate);
                    }
                }
                catch (Exception exception) when (exception is IOException or FormatException or UnauthorizedAccessException)
                {
                }
            }
        }

        return children;
    }
}
