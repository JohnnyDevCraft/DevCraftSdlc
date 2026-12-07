using System.Net.Sockets;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.ManagerSync;

/// <summary>
/// Turns a failed start of the callback listener into the R10 port message when the port could not be bound (review S4).
/// Kestrel reports a port in use as an <see cref="IOException"/>, but other bind failures arrive as a raw
/// <see cref="SocketException"/>: on Windows, a port inside a Hyper-V, WSL or Docker reserved range fails with WSAEACCES
/// (53682 is a known victim). Any other failure is returned unchanged.
/// </summary>
public static class ManagerCallbackBindFailure
{
    public static Exception Map(Exception failure, int port)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is SocketException or IOException)
            {
                return new ManagerCallbackPortInUseException(port, failure);
            }
        }

        return failure;
    }
}
