using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>
/// Closes a macOS Terminal or iTerm2 window by its tty with AppleScript [unverified: confirmed only by the operator's smoke
/// run; needs Automation consent]. Only the window whose tab has the run's tty is closed; the app itself is never quit or
/// killed (Spec R5.4, TASK-046).
/// </summary>
public sealed class MacWindowCloser : IWindowCloser
{
    public void Close(SessionIdentity identity)
    {
        var tty = identity.WindowHandle!.Trim().Replace("\"", "", StringComparison.Ordinal);
        var script = identity.TerminalId switch
        {
            "iterm2" => $"tell application \"iTerm2\" to repeat with w in windows\n repeat with t in tabs of w\n repeat with s in sessions of t\n if tty of s is \"{tty}\" then close w\n end repeat\n end repeat\n end repeat",
            "terminal" => $"tell application \"Terminal\" to close (every window whose tty of tab 1 is \"{tty}\")",
            _ => null,
        };
        if (script is null)
        {
            return;
        }

        var info = new ProcessStartInfo("/usr/bin/osascript") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        info.ArgumentList.Add("-e");
        info.ArgumentList.Add(script);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("osascript could not start.");
        var error = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(10000) || process.ExitCode != 0)
        {
            throw new InvalidOperationException($"osascript failed: {error.Trim()}");
        }
    }
}
