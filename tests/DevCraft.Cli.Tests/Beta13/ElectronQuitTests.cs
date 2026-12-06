using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// Quitting the desktop app never stops the service (Spec R6.6, TASK-067, TEST-068): the service, and the agents it
/// supervises, keep running when the window closes. Only the operator's explicit Stop in Settings stops it.
/// </summary>
public sealed class ElectronQuitTests
{
    [Fact]
    public void QuitHandlers_NeverStopTheService()
    {
        var main = RepoFiles.Read("src/DevCraft.UI/electron/main.cjs");

        foreach (Match handler in Regex.Matches(main, @"app\.on\('(?<event>[a-z-]+)'[\s\S]*?\n\}\);"))
        {
            Assert.DoesNotContain("serviceControl", handler.Value);
            Assert.DoesNotContain("'stop'", handler.Value);
        }

        Assert.DoesNotContain("before-quit", main);
        Assert.DoesNotContain("will-quit", main);
        // The only path to "service stop" is the renderer's explicit request through the IPC bridge.
        Assert.Single(Regex.Matches(main, @"serviceControl\(String\(verb\)\)"));
    }
}
