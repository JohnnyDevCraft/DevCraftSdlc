using DevCraft.Core.Automation;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Service.Tests.Processes;

/// <summary>The real process table of this platform, against processes with a known path and arguments (WI-160 R1).</summary>
[Collection(ServiceProcessCollection.Name)]
public sealed class ProcessTableLiveTests
{
    private static readonly IProcessTable Table = SessionPlatform.ProcessTable();

    private static void AssertSamePath(string expected, string? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(LinkedPath.Resolve(expected), LinkedPath.Resolve(actual), ignoreCase: !OperatingSystem.IsLinux());
    }

    [Fact]
    public void ReadsOwnPathAndArguments()
    {
        AssertSamePath(Environment.ProcessPath!, Table.ExecutablePath(Environment.ProcessId));

        var expected = Environment.GetCommandLineArgs()[1..];
        var actual = Table.Arguments(Environment.ProcessId);
        Assert.NotNull(actual);
        Assert.Equal(expected, actual.TakeLast(expected.Length));
    }

    [Fact]
    public async Task ReadsAChildsPathAndArguments()
    {
        using var service = new ServiceProcess();
        var child = await service.LaunchMcpAsync("two words");

        AssertSamePath(service.Executable, Table.ExecutablePath(child.Id));
        Assert.Equal(["mcp", "two words"], Table.Arguments(child.Id));
        Assert.Equal(["mcp", "two words"], Table.Arguments([child.Id])[child.Id]);
    }

    /// <summary>An installer replaces the file of a running service; the process must still be found.</summary>
    [Fact]
    public async Task ReplacedExecutable_StillReportsItsPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var service = new ServiceProcess();
        var child = await service.LaunchMcpAsync();
        AssertSamePath(service.Executable, Table.ExecutablePath(child.Id));

        var replacement = service.Executable + ".new";
        File.Copy(service.Executable, replacement);
        File.Move(replacement, service.Executable, overwrite: true);
        AssertSamePath(service.Executable, Table.ExecutablePath(child.Id));

        File.Delete(service.Executable);
        AssertSamePath(service.Executable, Table.ExecutablePath(child.Id));
        Assert.Equal(["mcp"], Table.Arguments(child.Id));
    }

    [Fact]
    public async Task AnEndedProcess_IsUnreadable()
    {
        using var service = new ServiceProcess();
        var child = await service.LaunchMcpAsync();
        child.Kill();
        child.WaitForExit();

        Assert.Null(Table.ExecutablePath(child.Id));
        Assert.Null(Table.Arguments(child.Id));
    }
}
