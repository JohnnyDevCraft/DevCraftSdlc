using DevCraft.Core.Logging;

namespace DevCraft.Service;

/// <summary>
/// Says once, on stderr and in the service log, that the API port is taken (WI-160 R15, R16). The exit code is 0 so launchd
/// and systemd do not start the service again and again; the message therefore says how to start it.
/// </summary>
public sealed class PortHeldReport(int port, TextWriter error, IServiceActivityLog log)
{
    public const int ExitCode = 0;

    public string Message =>
        $"Port {port} is already in use by another program, so the DevCraft service did not start and will stay stopped. Free the port, then run: devcraft service start";

    public int Write()
    {
        error.WriteLine(Message);
        log.Log(LogLevel.Error, "Service", "port-held", Message);
        return ExitCode;
    }
}
