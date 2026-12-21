namespace DevCraft.Core.ServiceControl;

/// <summary>Reads <c>GET /api/health</c> of the service on a loopback port.</summary>
public interface IServiceHealth
{
    /// <summary>Null when nothing answers like a DevCraft service.</summary>
    ServiceHealthAnswer? Read(int port);
}
