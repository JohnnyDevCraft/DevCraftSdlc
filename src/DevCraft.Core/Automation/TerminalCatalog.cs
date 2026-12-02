namespace DevCraft.Core.Automation;

/// <summary>How terminals are looked for: programs on PATH, files on disk, and the folders apps install into.</summary>
public sealed record TerminalProbe(Func<string, bool> OnPath, Func<string, bool> FileExists, string Home, string? LocalAppData)
{
    public static TerminalProbe System() => new(
        TerminalCommand.OnPath,
        path => File.Exists(path) || Directory.Exists(path),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
}

public sealed record TerminalLaunch(string File, string[] Arguments, string? Warning = null);

/// <summary>One terminal DevCraft can open a script in (R12, research Topic 12).</summary>
public sealed record TerminalEntry(
    string Id,
    string Name,
    TerminalPlatform Platform,
    Func<TerminalProbe, bool> Detect,
    Func<string, string, TerminalLaunch> Launcher)
{
    /// <summary>The program and arguments that open <paramref name="script"/>; Windows entries run it in <paramref name="windowsShell"/>.</summary>
    public TerminalLaunch Launch(string script, string windowsShell) => Launcher(script, windowsShell);
}

/// <summary>The terminals DevCraft knows per platform, and which are installed. Warp has no stable command interface and is left out.</summary>
public static class TerminalCatalog
{
    private const string Open = "/usr/bin/open";

    private static readonly TerminalEntry[] Mac =
    [
        new("terminal", "Terminal", TerminalPlatform.MacOS, _ => true, (s, _) => new(Open, ["-a", "Terminal", s])),
        MacApp("iterm2", "iTerm2", "iTerm", (s, _) => new(Open, ["-a", "iTerm", s])),
        MacApp("ghostty", "Ghostty", "Ghostty", (s, _) => new(Open, ["-na", "Ghostty", "--args", "-e", "/bin/sh", s])),
        MacApp("kitty", "kitty", "kitty", (s, _) => new(Open, ["-na", "kitty", "--args", "/bin/sh", s])),
        MacApp("alacritty", "Alacritty", "Alacritty", (s, _) => new(Open, ["-na", "Alacritty", "--args", "-e", "/bin/sh", s])),
        MacApp("wezterm", "WezTerm", "WezTerm", (s, _) => new(Open, ["-na", "WezTerm", "--args", "start", "--", "/bin/sh", s])),
    ];

    private static readonly TerminalEntry[] Linux =
    [
        LinuxApp("x-terminal-emulator", "System default (x-terminal-emulator)", ["-e"]),
        LinuxApp("gnome-terminal", "GNOME Terminal", ["--"]),
        LinuxApp("konsole", "Konsole", ["-e"]),
        LinuxApp("xfce4-terminal", "Xfce Terminal", ["-x"]),
        LinuxApp("tilix", "Tilix", ["-e"]),
        LinuxApp("kitty", "kitty", []),
        LinuxApp("alacritty", "Alacritty", ["-e"]),
        LinuxApp("wezterm", "WezTerm", ["start", "--"]),
        LinuxApp("ghostty", "Ghostty", ["-e"]),
        LinuxApp("xterm", "xterm", ["-e"]),
    ];

    private static readonly TerminalEntry[] Windows =
    [
        new("windows-terminal", "Windows Terminal", TerminalPlatform.Windows,
            p => p.OnPath("wt.exe") || (p.LocalAppData is not null && p.FileExists(p.LocalAppData.TrimEnd('\\', '/') + @"\Microsoft\WindowsApps\wt.exe")),
            (s, shell) => new("wt.exe", ["new-tab", "--title", "DevCraft", shell, .. PowerShellArgs(s)])),
        new("pwsh", "PowerShell 7", TerminalPlatform.Windows, p => p.OnPath("pwsh.exe"), (s, _) => new("pwsh.exe", PowerShellArgs(s))),
        new("powershell", "Windows PowerShell", TerminalPlatform.Windows, p => p.OnPath("powershell.exe"), (s, _) => new("powershell.exe", PowerShellArgs(s))),
        new("cmd", "Command Prompt", TerminalPlatform.Windows, p => p.OnPath("cmd.exe"), (s, shell) => new("cmd.exe", ["/k", shell, .. PowerShellArgs(s)])),
    ];

    public static IReadOnlyList<TerminalEntry> For(TerminalPlatform platform) => platform switch
    {
        TerminalPlatform.MacOS => Mac,
        TerminalPlatform.Windows => Windows,
        _ => Linux,
    };

    public static IReadOnlyList<(TerminalEntry Entry, bool Available)> Discover(TerminalPlatform platform, TerminalProbe probe) =>
        For(platform).Select(t => (t, Safe(() => t.Detect(probe)))).ToList();

    public static TerminalEntry? Find(TerminalPlatform platform, string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : For(platform).FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    internal static string[] PowerShellArgs(string script) => ["-NoLogo", "-ExecutionPolicy", "Bypass", "-File", script];

    private static TerminalEntry MacApp(string id, string name, string bundle, Func<string, string, TerminalLaunch> launch) =>
        new(id, name, TerminalPlatform.MacOS,
            p => p.FileExists($"/Applications/{bundle}.app") || p.FileExists(Path.Combine(p.Home, "Applications", $"{bundle}.app").Replace('\\', '/')),
            launch);

    private static TerminalEntry LinuxApp(string id, string name, string[] prefix) =>
        new(id, name, TerminalPlatform.Linux, p => p.OnPath(id), (s, _) => new(id, [.. prefix, "/bin/sh", s]));

    private static bool Safe(Func<bool> detect)
    {
        try
        {
            return detect();
        }
        catch (Exception)
        {
            return false;
        }
    }
}

/// <summary>Display variables for a terminal opened by the service on Linux (R12, TASK-042).</summary>
public static class LinuxDisplay
{
    public static readonly string[] Keys = ["DISPLAY", "WAYLAND_DISPLAY", "XDG_RUNTIME_DIR", "DBUS_SESSION_BUS_ADDRESS"];

    /// <summary>
    /// When neither <c>DISPLAY</c> nor <c>WAYLAND_DISPLAY</c> is set, imports the display variables from the systemd user
    /// manager (<paramref name="showEnvironment"/> returns <c>systemctl --user show-environment</c> output, or null).
    /// </summary>
    public static (Dictionary<string, string> Variables, string? Error) Resolve(Func<string, string?> getEnvironment, Func<string?> showEnvironment)
    {
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(getEnvironment("DISPLAY")) || !string.IsNullOrEmpty(getEnvironment("WAYLAND_DISPLAY")))
        {
            return (variables, null);
        }

        string? output;
        try
        {
            output = showEnvironment();
        }
        catch (Exception)
        {
            output = null;
        }

        foreach (var line in (output ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = line.IndexOf('=');
            if (equals > 0 && Keys.Contains(line[..equals]) && equals < line.Length - 1)
            {
                variables[line[..equals]] = line[(equals + 1)..];
            }
        }

        if (!variables.ContainsKey("DISPLAY") && !variables.ContainsKey("WAYLAND_DISPLAY"))
        {
            return (variables, "No graphical session is available to the DevCraft service: DISPLAY and WAYLAND_DISPLAY are not set, and `systemctl --user show-environment` does not have them. From your desktop session run `systemctl --user import-environment DISPLAY WAYLAND_DISPLAY XDG_RUNTIME_DIR DBUS_SESSION_BUS_ADDRESS`, then try again.");
        }

        return (variables, null);
    }
}
