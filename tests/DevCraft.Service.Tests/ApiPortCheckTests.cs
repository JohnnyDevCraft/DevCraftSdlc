using System.Net;
using System.Net.Sockets;
using DevCraft.Service.Tests.Processes;

namespace DevCraft.Service.Tests;

/// <summary>The port check agrees with Kestrel about a held loopback port (WI-160 R15).</summary>
public sealed class ApiPortCheckTests
{
    private static Socket Hold(IPAddress address, int port)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(address, port));
        socket.Listen();
        return socket;
    }

    /// <summary>A computer without IPv6 loopback cannot hold the port there, so the IPv6 cases do not apply to it.</summary>
    private static bool HasIPv6Loopback()
    {
        try
        {
            Hold(IPAddress.IPv6Loopback, 0).Dispose();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    [Fact]
    public void FreePort_IsNotHeld_AndStaysFree()
    {
        var port = ServiceProcess.FreePort();
        var check = new ApiPortCheck();

        Assert.False(check.IsHeld(port));
        Assert.False(check.IsHeld(port));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PortInUseOnEitherFamily_IsHeld(bool onIPv4, bool onIPv6)
    {
        if (onIPv6 && !HasIPv6Loopback())
        {
            return;
        }

        var port = ServiceProcess.FreePort();
        using var first = onIPv4 ? Hold(IPAddress.Loopback, port) : null;
        using var second = onIPv6 ? Hold(IPAddress.IPv6Loopback, port) : null;

        Assert.True(new ApiPortCheck().IsHeld(port));
    }

    [Theory]
    [InlineData(SocketError.AddressNotAvailable)]
    [InlineData(SocketError.AddressFamilyNotSupported)]
    [InlineData(SocketError.AccessDenied)]
    public void AddressNotAvailable_IsNotHeld(SocketError error)
    {
        var check = new ApiPortCheck(_ => throw new SocketException((int)error));

        Assert.False(check.IsHeld(5599));
    }

    [Fact]
    public void AddressInUseOnTheSecondFamily_IsHeld()
    {
        var check = new ApiPortCheck(endpoint =>
        {
            if (endpoint.AddressFamily == AddressFamily.InterNetworkV6)
            {
                throw new SocketException((int)SocketError.AddressAlreadyInUse);
            }
        });

        Assert.True(check.IsHeld(5599));
    }
}
