using DevCraft.Core.Launching;

namespace DevCraft.Core.Tests.Launching;

/// <summary>WI-143 R1.12, TEST-031: Linux launches need a graphical session and run in their own systemd scope, as agent terminals do.</summary>
public class LinuxLaunchTests
{
    private static readonly DetachedLaunch Konsole = new("konsole", ["--workdir", "/home/me/r"], "/home/me/r");

    [Fact]
    public void NoDisplayGivesTheExistingActionableMessage()
    {
        var (launch, _, error) = LinuxLaunch.Prepare(Konsole, _ => null, () => null, _ => true, () => true);

        Assert.Null(launch);
        Assert.Contains("systemctl --user import-environment", error, StringComparison.Ordinal);
    }

    [Fact]
    public void UnderSystemdTheLaunchRunsInAUserScope()
    {
        var environment = new Dictionary<string, string> { ["DISPLAY"] = ":0", ["INVOCATION_ID"] = "abc" };

        var (launch, _, error) = LinuxLaunch.Prepare(Konsole, environment.GetValueOrDefault, () => null, name => name == "systemd-run", () => true);

        Assert.Null(error);
        Assert.Equal("systemd-run", launch!.File);
        Assert.Equal(["--user", "--scope", "--quiet", "--collect", "--", "konsole", "--workdir", "/home/me/r"], launch.Arguments);
        Assert.Equal("/home/me/r", launch.WorkingDirectory);
    }

    [Fact]
    public void DisplayImportedFromSystemdIsPassedOn()
    {
        var (launch, variables, error) = LinuxLaunch.Prepare(Konsole, _ => null, () => "DISPLAY=:1\nXDG_RUNTIME_DIR=/run/user/1000\n", _ => false, () => false);

        Assert.Null(error);
        Assert.Equal(Konsole, launch);
        Assert.Equal(":1", variables["DISPLAY"]);
    }
}
