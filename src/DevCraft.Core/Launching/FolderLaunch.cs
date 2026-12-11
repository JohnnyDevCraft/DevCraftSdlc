using DevCraft.Core.Automation;

namespace DevCraft.Core.Launching;

/// <summary>
/// The launch that opens a folder in VS Code or a new terminal window or tab (WI-143 R1.3, R1.8; Research Topic 5).
/// Every folder is rooted, so it can never be read as an option. On Windows a terminal never gets the folder as an
/// argument, only as the working directory; VS Code (Code.exe) does get it as an argument.
/// </summary>
public static class FolderLaunch
{
    private const string Open = "/usr/bin/open";

    /// <summary>The terminal's open-a-folder launch, or null when the terminal has no confirmed form.</summary>
    public static DetachedLaunch? Terminal(TerminalPlatform platform, string terminalId, string directory) =>
        TerminalCatalog.Find(platform, terminalId)?.FolderLauncher?.Invoke(directory);

    public static DetachedLaunch VsCode(TerminalPlatform platform, EditorInstall install, string directory)
    {
        if (platform == TerminalPlatform.MacOS && install.Path.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            return new DetachedLaunch(Open, ["-a", install.Path, directory], directory);
        }

        // Windows: the resolved Code.exe, never code.cmd (cmd.exe would re-parse the folder). Linux: the resolved code.
        return new DetachedLaunch(install.Path, [directory], directory);
    }

    /// <summary><c>open -a App dir</c>: the app opens a new window at the folder.</summary>
    internal static Func<string, DetachedLaunch> MacOpen(string app) => directory => new(Open, ["-a", app, directory], directory);

    /// <summary><c>open -na App --args flags... dir</c>: a new instance whose own flag names the folder.</summary>
    internal static Func<string, DetachedLaunch> MacArgs(string app, params string[] flags) =>
        directory => new(Open, ["-na", app, "--args", .. flags, directory], directory);

    internal static Func<string, DetachedLaunch> Flag(string program, params string[] flags) =>
        directory => new(program, [.. flags, directory], directory);

    internal static Func<string, DetachedLaunch> EqualsFlag(string program, string flag) =>
        directory => new(program, [$"{flag}={directory}"], directory);

    /// <summary>The program with no folder argument; it starts in the working directory.</summary>
    internal static Func<string, DetachedLaunch> InDirectory(string program, params string[] arguments) =>
        directory => new(program, arguments, directory);

    /// <summary>A Windows shell in its own console window: no arguments at all, the folder is the working directory.</summary>
    internal static Func<string, DetachedLaunch> WindowsConsole(string program) =>
        directory => new(program, [], directory, UseShellExecute: true);
}
