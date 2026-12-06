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

/// <summary>
/// The program and arguments that open a console window, with the catalog id of the terminal it uses and, when the
/// operator's preferred terminal was missing or failed, that preferred id (Spec R3.5).
/// </summary>
public sealed record TerminalLaunch(string File, string[] Arguments, string? Warning = null, string? Id = null, string? FellBackFrom = null);

/// <summary>
/// One terminal DevCraft can open a script in (R12, research Topic 12), and how DevCraft can close its windows
/// (<paramref name="Close"/>, Spec R3.4, R5.4).
/// </summary>
public sealed record TerminalEntry(
    string Id,
    string Name,
    TerminalPlatform Platform,
    Func<TerminalProbe, bool> Detect,
    Func<string, string, TerminalLaunch> Launcher,
    TerminalClose Close)
{
    /// <summary>The program and arguments that open <paramref name="script"/>; Windows entries run it in <paramref name="windowsShell"/>.</summary>
    public TerminalLaunch Launch(string script, string windowsShell) => Launcher(script, windowsShell) with { Id = Id };
}

/// <summary>The terminals DevCraft knows per platform, and which are installed. Warp has no stable command interface and is left out.</summary>
public static class TerminalCatalog
{
    private const string Open = "/usr/bin/open";

    private static readonly TerminalEntry[] Mac =
    [
        // Terminal and iTerm2 keep a window after its script exits; DevCraft closes it by tty with AppleScript. Limited
        // until the operator's macOS smoke run confirms the close (TASK-046); the close is attempted either way.
        new("terminal", "Terminal", TerminalPlatform.MacOS, _ => true, (s, _) => new(Open, ["-a", "Terminal", s]), TerminalClose.Limited),
        MacApp("iterm2", "iTerm2", "iTerm", (s, _) => new(Open, ["-a", "iTerm", s]), TerminalClose.Limited),
        MacApp("ghostty", "Ghostty", "Ghostty", (s, _) => new(Open, ["-na", "Ghostty", "--args", "-e", "/bin/sh", s]), TerminalClose.OnExit),
        MacApp("kitty", "kitty", "kitty", (s, _) => new(Open, ["-na", "kitty", "--args", "/bin/sh", s]), TerminalClose.OnExit),
        MacApp("alacritty", "Alacritty", "Alacritty", (s, _) => new(Open, ["-na", "Alacritty", "--args", "-e", "/bin/sh", s]), TerminalClose.OnExit),
        MacApp("wezterm", "WezTerm", "WezTerm", (s, _) => new(Open, ["-na", "WezTerm", "--args", "start", "--", "/bin/sh", s]), TerminalClose.OnExit),
    ];

    private static readonly TerminalEntry[] Linux =
    [
        LinuxApp("x-terminal-emulator", "System default (x-terminal-emulator)", ["-e"]),
        LinuxApp("gnome-terminal", "GNOME Terminal", ["--"]),
        LinuxApp("ptyxis", "Ptyxis", ["--"]),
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
            (s, shell) => new("wt.exe", ["new-tab", "--title", "DevCraft", shell, .. PowerShellArgs(s)]), TerminalClose.OnExit),
        new("pwsh", "PowerShell 7", TerminalPlatform.Windows, p => p.OnPath("pwsh.exe"), (s, _) => new("pwsh.exe", PowerShellArgs(s)), TerminalClose.OnExit),
        new("powershell", "Windows PowerShell", TerminalPlatform.Windows, p => p.OnPath("powershell.exe"), (s, _) => new("powershell.exe", PowerShellArgs(s)), TerminalClose.OnExit),
        // /c, not /k: the window closes when the script exits (Spec R3.6).
        new("cmd", "Command Prompt", TerminalPlatform.Windows, p => p.OnPath("cmd.exe"), (s, shell) => new("cmd.exe", ["/c", shell, .. PowerShellArgs(s)]), TerminalClose.OnExit),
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

    private static TerminalEntry MacApp(string id, string name, string bundle, Func<string, string, TerminalLaunch> launch, TerminalClose close) =>
        new(id, name, TerminalPlatform.MacOS,
            p => p.FileExists($"/Applications/{bundle}.app") || p.FileExists(Path.Combine(p.Home, "Applications", $"{bundle}.app").Replace('\\', '/')),
            launch, close);

    /// <summary>Linux terminals close their window when the script exits.</summary>
    private static TerminalEntry LinuxApp(string id, string name, string[] prefix) =>
        new(id, name, TerminalPlatform.Linux, p => p.OnPath(id), (s, _) => new(id, [.. prefix, "/bin/sh", s]), TerminalClose.OnExit);

    /// <summary>The close capability of a terminal id on a platform; an unknown id is <see cref="TerminalClose.Limited"/>.</summary>
    public static TerminalClose CloseOf(TerminalPlatform platform, string? id) => Find(platform, id)?.Close ?? TerminalClose.Limited;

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
