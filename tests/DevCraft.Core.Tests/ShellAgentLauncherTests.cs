using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

public class ShellAgentLauncherTests
{
    [Fact]
    public void Stop_ProcessNotStartedByLauncher_IsLeftRunning()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var other = Process.Start(new ProcessStartInfo("sleep", "30") { UseShellExecute = false })!;
        try
        {
            var launcher = new ShellAgentLauncher(new OperatorShell("/bin/sh", windows: false));

            launcher.Stop(other.Id);

            Assert.False(other.WaitForExit(1000));
        }
        finally
        {
            other.Kill();
        }
    }
}
