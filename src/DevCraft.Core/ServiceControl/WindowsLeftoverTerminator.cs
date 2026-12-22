using System.ComponentModel;
using System.Diagnostics;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// Windows has no graceful signal, so the only gentle way is the API stop, sent only when the service that answers on the
/// port belongs to this install (WI-160 D5). Otherwise the process is ended at once.
/// </summary>
public sealed class WindowsLeftoverTerminator(IGracefulStop ownService) : ILeftoverTerminator
{
    public bool RequestStop(int pid) => ownService.Request();

    public void Force(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.Kill(entireProcessTree: false);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Gone already, or not ours to end; the sweep looks again and names it when it is still there.
        }
    }
}
