using DevCraft.Core.Automation;
using DevCraft.Core.Launching;

namespace DevCraft.Core.Tests.Launching;

/// <summary>
/// WI-143 R1.8, TEST-022: every Open in Terminal form is an argument list. Paths with spaces, Unicode and shell
/// metacharacters stay one argument; on Windows the folder is only ever the working directory.
/// </summary>
public class FolderLaunchArgumentsTests
{
    public static readonly string[] UnixPaths =
    [
        "/Users/me/My Repos/api", "/Users/me/répertoire/日本", "/tmp/a;b", "/tmp/a&b", "/tmp/$HOME", "/tmp/`id`", "/tmp/it's",
        "/tmp/say \"hi\"", "/tmp/100%", "/tmp/-rf",
    ];

    public static readonly string[] WindowsPaths =
    [
        @"C:\Users\me\My Repos\api", @"C:\Users\me\répertoire\日本", @"C:\tmp\a;b", @"C:\tmp\a&b", @"C:\tmp\%PATH%", @"C:\tmp\it's", @"C:\tmp\-rf",
    ];

    /// <summary>Platform, terminal id, expected file, arguments before the folder, arguments after it (null: no folder argument).</summary>
    public static readonly (TerminalPlatform Platform, string Id, string File, string[] Before, string[]? After)[] Forms =
    [
        (TerminalPlatform.MacOS, "terminal", "/usr/bin/open", ["-a", "Terminal"], []),
        (TerminalPlatform.MacOS, "iterm2", "/usr/bin/open", ["-a", "iTerm"], []),
        (TerminalPlatform.MacOS, "ghostty", "/usr/bin/open", ["-a", "Ghostty"], []),
        (TerminalPlatform.MacOS, "kitty", "/usr/bin/open", ["-na", "kitty", "--args", "--directory"], []),
        (TerminalPlatform.MacOS, "alacritty", "/usr/bin/open", ["-na", "Alacritty", "--args", "--working-directory"], []),
        (TerminalPlatform.MacOS, "wezterm", "/usr/bin/open", ["-na", "WezTerm", "--args", "start", "--cwd"], []),
        (TerminalPlatform.Linux, "ptyxis", "ptyxis", ["--working-directory"], []),
        (TerminalPlatform.Linux, "alacritty", "alacritty", ["--working-directory"], []),
        (TerminalPlatform.Linux, "konsole", "konsole", ["--workdir"], []),
        (TerminalPlatform.Linux, "kitty", "kitty", ["--directory"], []),
        (TerminalPlatform.Linux, "wezterm", "wezterm", ["start", "--cwd"], []),
        (TerminalPlatform.Linux, "xterm", "xterm", [], null),
        (TerminalPlatform.Windows, "windows-terminal", "wt.exe", ["-d", "."], null),
        (TerminalPlatform.Windows, "pwsh", "pwsh.exe", [], null),
        (TerminalPlatform.Windows, "powershell", "powershell.exe", [], null),
        (TerminalPlatform.Windows, "cmd", "cmd.exe", [], null),
    ];

    public static TheoryData<int, string> Cases()
    {
        var data = new TheoryData<int, string>();
        for (var i = 0; i < Forms.Length; i++)
        {
            foreach (var path in Forms[i].Platform == TerminalPlatform.Windows ? WindowsPaths : UnixPaths)
            {
                data.Add(i, path);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void FormIsExactArgumentList(int form, string path)
    {
        var (platform, id, file, before, after) = Forms[form];

        var launch = FolderLaunch.Terminal(platform, id, path)!;

        Assert.Equal(file, launch.File);
        Assert.Equal(path, launch.WorkingDirectory);
        Assert.Equal(after is null ? before : [.. before, path, .. after], launch.Arguments);
        if (platform == TerminalPlatform.Windows)
        {
            Assert.DoesNotContain(launch.Arguments, a => a.Contains(path, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("gnome-terminal")]
    [InlineData("xfce4-terminal")]
    [InlineData("tilix")]
    [InlineData("ghostty")]
    public void LinuxEqualsFormKeepsFolderInOneArgument(string id)
    {
        foreach (var path in UnixPaths)
        {
            var launch = FolderLaunch.Terminal(TerminalPlatform.Linux, id, path)!;

            Assert.Equal(id, launch.File);
            Assert.Equal(["--working-directory=" + path], launch.Arguments);
        }
    }

    [Fact]
    public void WindowsShellsUseShellExecuteForTheirOwnConsoleAndTerminalDoesNot()
    {
        Assert.True(FolderLaunch.Terminal(TerminalPlatform.Windows, "pwsh", @"C:\x")!.UseShellExecute);
        Assert.False(FolderLaunch.Terminal(TerminalPlatform.Windows, "windows-terminal", @"C:\x")!.UseShellExecute);
        Assert.False(FolderLaunch.Terminal(TerminalPlatform.MacOS, "terminal", "/x")!.UseShellExecute);
    }
}
