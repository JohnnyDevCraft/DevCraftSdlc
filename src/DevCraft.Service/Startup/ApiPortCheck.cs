using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;

namespace DevCraft.Service;

/// <summary>
/// Binds the port on both loopback addresses with the socket Kestrel itself would use, then lets it go. "Address in use" on
/// either one means held, exactly when Kestrel would refuse to start. Any other failure, such as a computer without IPv6
/// loopback, is left for Kestrel to judge.
/// </summary>
public sealed class ApiPortCheck(Action<IPEndPoint>? bind = null) : IApiPortCheck
{
    private static readonly IPAddress[] Loopbacks = [IPAddress.Loopback, IPAddress.IPv6Loopback];

    private readonly Action<IPEndPoint> _bind = bind ?? BindOnce;

    public bool IsHeld(int port) => Loopbacks.Any(address => IsInUse(new IPEndPoint(address, port)));

    private bool IsInUse(IPEndPoint endpoint)
    {
        try
        {
            _bind(endpoint);
            return false;
        }
        catch (SocketException exception)
        {
            return exception.SocketErrorCode == SocketError.AddressAlreadyInUse;
        }
    }

    private static void BindOnce(IPEndPoint endpoint)
    {
        using var socket = SocketTransportOptions.CreateDefaultBoundListenSocket(endpoint);
        socket.Listen();
    }
}
