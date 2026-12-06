using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DevCraft.Core.Automation;

/// <summary>
/// Closes a macOS Terminal or iTerm2 window by its tty with AppleScript [unverified: confirmed only by the operator's smoke
/// run; needs Automation consent]. Only the window whose tab has the run's tty is closed; the app itself is never quit or
/// killed (Spec R5.4, TASK-046).
/// </summary>
public sealed class MacWindowCloser : IWindowCloser
{
    private static readonly Regex Tty = new(@"^/dev/ttys?[0-9]+$", RegexOptions.CultureInvariant);

    /// <summary>Whether a saved window handle is a plain macOS tty path, the only thing put into the AppleScript.</summary>
    public static bool IsTty(string? handle) => handle is not null && Tty.IsMatch(handle);

    public void Close(SessionIdentity identity)
    {
        // Hardening (security review round 2 #1): the handle comes from a 0700 folder, but nothing that is not a tty path
        // ever reaches osascript.
        var tty = identity.WindowHandle;
        if (!IsTty(tty))
        {
            throw new InvalidOperationException($"The saved window handle of run {identity.RunId} is not a tty path; the window was left open.");
        }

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
