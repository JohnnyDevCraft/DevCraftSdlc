using System.ComponentModel;
using System.Diagnostics;

namespace DevCraft.Cli.Settings;

/// <summary>Opens a URL with the operating system's default handler (open, xdg-open, or the Windows shell).</summary>
public sealed class ProcessBrowserLauncher : IBrowserLauncher
{
    public bool Open(string url)
    {
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(url) { UseShellExecute = true }
            : new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open", [url]) { UseShellExecute = false };
        try
        {
            using Process? process = Process.Start(start);
            return process is not null;
        }
        catch (Win32Exception)
        {
            // No browser handler: the caller already printed the URL for the operator to open by hand.
            return false;
        }
    }
}
