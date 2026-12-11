using System.Diagnostics;
using DevCraft.Core.Automation;
using DevCraft.Core.Launching;

namespace DevCraft.Core.Tests.Launching;

/// <summary>WI-143 R1.9, R1.11: the shared launcher starts nothing when client launches are disabled, so tests and CI never open a window.</summary>
public class ProcessDetachedLauncherTests
{
    [Fact]
    public void DisabledByEnvironmentDoesNotStart()
    {
        var started = new List<ProcessStartInfo>();
        var launcher = new ProcessDetachedLauncher(
            TerminalPlatform.MacOS,
            name => name == ProcessDetachedLauncher.DisableVariable ? "1" : null,
            info => { started.Add(info); return true; });

        var result = launcher.Start(new DetachedLaunch("/usr/bin/open", ["-a", "Terminal", "/tmp/x"], "/tmp/x"));

        Assert.Empty(started);
        Assert.False(result.Launched);
        Assert.Contains("disabled", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StartsWithArgumentListAndNoShell()
    {
        var started = new List<ProcessStartInfo>();
        var launcher = new ProcessDetachedLauncher(TerminalPlatform.MacOS, _ => null, info => { started.Add(info); return true; });

        var result = launcher.Start(new DetachedLaunch("/usr/bin/open", ["-a", "Terminal", "/tmp/a b;c"], "/tmp/a b;c"));

        var info = Assert.Single(started);
        Assert.True(result.Launched);
        Assert.False(info.UseShellExecute);
        Assert.False(info.RedirectStandardOutput);
        Assert.Equal(["-a", "Terminal", "/tmp/a b;c"], info.ArgumentList);
        Assert.Equal("/tmp/a b;c", info.WorkingDirectory);
    }
}
