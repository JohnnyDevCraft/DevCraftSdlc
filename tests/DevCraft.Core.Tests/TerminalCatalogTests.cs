using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

public class TerminalCatalogTests
{
    private static TerminalProbe Probe(string[]? onPath = null, string[]? files = null) =>
        new(name => (onPath ?? []).Contains(name), path => (files ?? []).Contains(path), "/Users/me", @"C:\Users\me\AppData\Local");

    [Fact]
    public void MacOS_DetectsAppsInApplicationsFolders()
    {
        var probe = Probe(files: ["/Applications/iTerm.app", "/Users/me/Applications/Ghostty.app"]);

        var found = TerminalCatalog.Discover(TerminalPlatform.MacOS, probe).Where(t => t.Available).Select(t => t.Entry.Id).ToList();

        Assert.Equal(["terminal", "iterm2", "ghostty"], found);
        Assert.DoesNotContain(TerminalCatalog.For(TerminalPlatform.MacOS), t => t.Id == "warp");
    }

    [Fact]
    public void Linux_DetectsOnPath()
    {
        var found = TerminalCatalog.Discover(TerminalPlatform.Linux, Probe(onPath: ["konsole", "kitty"]))
            .Where(t => t.Available).Select(t => t.Entry.Id).ToList();

        Assert.Equal(["konsole", "kitty"], found);
    }

    [Fact]
    public void Windows_DetectsWtAndPwsh()
    {
        var probe = Probe(onPath: ["pwsh.exe", "cmd.exe"], files: [@"C:\Users\me\AppData\Local\Microsoft\WindowsApps\wt.exe"]);

        var found = TerminalCatalog.Discover(TerminalPlatform.Windows, probe).Where(t => t.Available).Select(t => t.Entry.Id).ToList();

        Assert.Equal(["windows-terminal", "pwsh", "cmd"], found);
    }

    public static TheoryData<TerminalPlatform, string, string, string[]> Shapes => new()
    {
        { TerminalPlatform.MacOS, "terminal", "/usr/bin/open", ["-a", "Terminal", "/d/a.command"] },
        { TerminalPlatform.MacOS, "iterm2", "/usr/bin/open", ["-a", "iTerm", "/d/a.command"] },
        { TerminalPlatform.MacOS, "ghostty", "/usr/bin/open", ["-na", "Ghostty", "--args", "-e", "/bin/sh", "/d/a.command"] },
        { TerminalPlatform.MacOS, "kitty", "/usr/bin/open", ["-na", "kitty", "--args", "/bin/sh", "/d/a.command"] },
        { TerminalPlatform.MacOS, "alacritty", "/usr/bin/open", ["-na", "Alacritty", "--args", "-e", "/bin/sh", "/d/a.command"] },
        { TerminalPlatform.MacOS, "wezterm", "/usr/bin/open", ["-na", "WezTerm", "--args", "start", "--", "/bin/sh", "/d/a.command"] },
        { TerminalPlatform.Linux, "x-terminal-emulator", "x-terminal-emulator", ["-e", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "gnome-terminal", "gnome-terminal", ["--", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "konsole", "konsole", ["-e", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "xfce4-terminal", "xfce4-terminal", ["-x", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "tilix", "tilix", ["-e", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "kitty", "kitty", ["/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "alacritty", "alacritty", ["-e", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "wezterm", "wezterm", ["start", "--", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "ghostty", "ghostty", ["-e", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Linux, "xterm", "xterm", ["-e", "/bin/sh", "/d/a.sh"] },
        { TerminalPlatform.Windows, "windows-terminal", "wt.exe", ["new-tab", "--title", "DevCraft", "pwsh", "-NoLogo", "-ExecutionPolicy", "Bypass", "-File", @"C:\d\a.ps1"] },
        { TerminalPlatform.Windows, "pwsh", "pwsh.exe", ["-NoLogo", "-ExecutionPolicy", "Bypass", "-File", @"C:\d\a.ps1"] },
        { TerminalPlatform.Windows, "powershell", "powershell.exe", ["-NoLogo", "-ExecutionPolicy", "Bypass", "-File", @"C:\d\a.ps1"] },
        { TerminalPlatform.Windows, "cmd", "cmd.exe", ["/k", "pwsh", "-NoLogo", "-ExecutionPolicy", "Bypass", "-File", @"C:\d\a.ps1"] },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Launch_ArgumentShape_PerTerminal(TerminalPlatform platform, string id, string file, string[] arguments)
    {
        var script = platform switch { TerminalPlatform.MacOS => "/d/a.command", TerminalPlatform.Windows => @"C:\d\a.ps1", _ => "/d/a.sh" };
        var entry = TerminalCatalog.For(platform).Single(t => t.Id == id);

        var launch = entry.Launch(script, "pwsh");

        Assert.Equal(file, launch.File);
        Assert.Equal(arguments, launch.Arguments);
    }

    [Fact]
    public void EveryEntry_HasALaunchShapeTest()
    {
        var tested = Shapes.Select(row => ((TerminalPlatform)row[0], (string)row[1])).ToHashSet();

        foreach (var platform in Enum.GetValues<TerminalPlatform>())
        {
            Assert.All(TerminalCatalog.For(platform), t => Assert.Contains((platform, t.Id), tested));
        }
    }
}

public class TerminalCommandTests
{
    private static TerminalProbe Probe(params string[] onPath) => new(onPath.Contains, _ => false, "/home/me", null);

    [Fact]
    public void EmptySelection_UsesPlatformDefault()
    {
        var launch = TerminalCommand.Resolve(TerminalPlatform.Linux, "/d/a.sh", "pwsh", "", Probe("konsole", "xterm"));

        Assert.Equal("konsole", launch.File);
        Assert.Null(launch.Warning);
    }

    [Fact]
    public void Selection_Available_IsUsed()
    {
        var launch = TerminalCommand.Resolve(TerminalPlatform.Linux, "/d/a.sh", "pwsh", "kitty", Probe("konsole", "kitty"));

        Assert.Equal(("kitty", (string?)null), (launch.File, launch.Warning));
    }

    [Theory]
    [InlineData("tilix")]
    [InlineData("no-such-terminal")]
    public void SelectionMissing_FallsBackAndWarns(string selected)
    {
        var launch = TerminalCommand.Resolve(TerminalPlatform.Linux, "/d/a.sh", "pwsh", selected, Probe("xterm"));

        Assert.Equal("xterm", launch.File);
        Assert.Contains(selected, launch.Warning);
    }

    [Fact]
    public void MacDefault_IsTerminal_WindowsDefault_IsOperatorShell()
    {
        Assert.Equal(["-a", "Terminal", "/d/a.command"], TerminalCommand.Resolve(TerminalPlatform.MacOS, "/d/a.command", "pwsh", "", Probe()).Arguments);
        var windows = TerminalCommand.Resolve(TerminalPlatform.Windows, @"C:\d\a.ps1", @"C:\pwsh\pwsh.exe", "", Probe());
        Assert.Equal(@"C:\pwsh\pwsh.exe", windows.File);
    }
}

public class LinuxDisplayTests
{
    [Fact]
    public void DisplaySet_NothingImported()
    {
        var result = LinuxDisplay.Resolve(key => key == "DISPLAY" ? ":0" : null, () => throw new InvalidOperationException("not called"));

        Assert.Null(result.Error);
        Assert.Empty(result.Variables);
    }

    [Fact]
    public void MissingDisplay_ImportsFromSystemdEnvironment()
    {
        const string environment = "HOME=/home/me\nWAYLAND_DISPLAY=wayland-0\nXDG_RUNTIME_DIR=/run/user/1000\nDBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/1000/bus\nDISPLAY=:0\nPATH=/usr/bin\n";

        var result = LinuxDisplay.Resolve(_ => null, () => environment);

        Assert.Null(result.Error);
        Assert.Equal(":0", result.Variables["DISPLAY"]);
        Assert.Equal("wayland-0", result.Variables["WAYLAND_DISPLAY"]);
        Assert.Equal("/run/user/1000", result.Variables["XDG_RUNTIME_DIR"]);
        Assert.Equal("unix:path=/run/user/1000/bus", result.Variables["DBUS_SESSION_BUS_ADDRESS"]);
        Assert.False(result.Variables.ContainsKey("PATH"));
    }

    [Fact]
    public void StillMissing_FailsWithClearError()
    {
        var result = LinuxDisplay.Resolve(_ => null, () => "HOME=/home/me\n");

        Assert.Contains("DISPLAY", result.Error);
        Assert.Contains("systemctl --user import-environment", result.Error);
    }

    [Fact]
    public void SystemctlFails_FailsWithClearError()
    {
        var result = LinuxDisplay.Resolve(_ => null, () => null);

        Assert.NotNull(result.Error);
    }
}
