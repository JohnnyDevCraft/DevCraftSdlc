using System.Net;
using System.Net.Sockets;
using DevCraft.Core.Automation;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Service.Tests.Processes;

/// <summary>The sweep against real processes: the leftover goes, the <c>mcp</c> server stays (WI-160 TEST-039).</summary>
[Collection(ServiceProcessCollection.Name)]
public sealed class LeftoverSweepProcessTests
{
    /// <summary>SIGSTOP on Linux: the process then acts on nothing but SIGKILL.</summary>
    private const int Pause = 19;

    private static readonly IProcessTable Table = SessionPlatform.ProcessTable();

    private static SweepResult Sweep(ServiceProcess service) =>
        LeftoverSweeper.ForCurrentPlatform(new ServicePaths(service.Executable, service.Root, service.DataFolder, service.Port), Table)
            .Sweep(service.Executable);

    private static void AssertPortFree(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        listener.Stop();
    }

    [Fact]
    public async Task Leftover_IsEnded_AndTheMcpServerSurvives()
    {
        using var service = new ServiceProcess();
        using var other = new ServiceProcess();
        await service.StartHealthyAsync();
        var mcp = await service.LaunchMcpAsync();
        var elsewhere = await other.LaunchMcpAsync();

        var result = Sweep(service);

        Assert.True(result.Ok, result.Error);
        var swept = Assert.Single(result.Processes);
        Assert.Equal(service.Pid, swept.Pid);
        Assert.Equal(SweepOutcome.Graceful, swept.Outcome);
        Assert.NotNull(await service.WaitForExitAsync(TimeSpan.FromSeconds(5)));
        AssertPortFree(service.Port);
        Assert.False(mcp.HasExited);
        Assert.False(elsewhere.HasExited);
    }

    [Fact]
    public async Task PausedLeftover_IsForced()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using var service = new ServiceProcess();
        await service.StartHealthyAsync();
        var mcp = await service.LaunchMcpAsync();
        Assert.True(Table.Signal(service.Pid, Pause));

        var result = Sweep(service);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(SweepOutcome.Forced, Assert.Single(result.Processes).Outcome);
        AssertPortFree(service.Port);
        Assert.False(mcp.HasExited);
    }

    [Fact]
    public async Task NothingLeft_FindsNothing()
    {
        using var service = new ServiceProcess();
        var mcp = await service.LaunchMcpAsync();

        var result = Sweep(service);

        Assert.True(result.Ok, result.Error);
        Assert.Empty(result.Processes);
        Assert.False(mcp.HasExited);
    }
}
