namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The callback port is taken by another program (R10). The service keeps running; the operator frees the port and tries again.</summary>
public sealed class ManagerCallbackPortInUseException(int port, Exception? inner = null)
    : Exception(ManagerOAuthDefaults.PortInUseMessage(port), inner)
{
    public int Port { get; } = port;
}
