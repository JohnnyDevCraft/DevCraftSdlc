using System.Net.Sockets;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Service.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// Review S4 (R10): every way Kestrel reports that the callback port cannot be bound becomes the plain port message.
/// On Windows a port inside a Hyper-V, WSL or Docker reserved range fails with a raw <see cref="SocketException"/>
/// (WSAEACCES) instead of the <see cref="IOException"/> Kestrel uses for a port in use.
/// </summary>
public class ManagerCallbackBindFailureTests
{
    [Theory]
    [InlineData(SocketError.AccessDenied)]
    [InlineData(SocketError.AddressAlreadyInUse)]
    [InlineData(SocketError.AddressNotAvailable)]
    public void SocketErrorBecomesThePortMessage(SocketError error)
    {
        var mapped = ManagerCallbackBindFailure.Map(new SocketException((int)error), 53682);

        Assert.Equal(ManagerOAuthDefaults.PortInUseMessage(53682), Assert.IsType<ManagerCallbackPortInUseException>(mapped).Message);
    }

    [Fact]
    public void WrappedSocketErrorBecomesThePortMessage()
    {
        var mapped = ManagerCallbackBindFailure.Map(new InvalidOperationException("bind failed", new SocketException((int)SocketError.AccessDenied)), 53682);

        Assert.IsType<ManagerCallbackPortInUseException>(mapped);
    }

    [Fact]
    public void PortInUseIOExceptionBecomesThePortMessage()
    {
        Assert.IsType<ManagerCallbackPortInUseException>(ManagerCallbackBindFailure.Map(new IOException("Failed to bind"), 53682));
    }

    [Fact]
    public void OtherFailuresAreKept()
    {
        var failure = new InvalidOperationException("not a bind failure");

        Assert.Same(failure, ManagerCallbackBindFailure.Map(failure, 53682));
    }
}
