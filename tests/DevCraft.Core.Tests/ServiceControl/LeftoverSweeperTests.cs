using DevCraft.Core.Automation;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>Which processes the sweep ends, how, and which it never touches (WI-160 R1, R1a, R3, R4, R7).</summary>
public sealed class LeftoverSweeperTests
{
    private const int Caller = 900;
    private const string Service = "/home/u/.DevCraft/devcraft-service";

    private static readonly DateTime Started = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeProcessTable _table = new();
    private readonly FakeWaitClock _time = new();

    public LeftoverSweeperTests() => Add(Caller, "/home/u/.DevCraft/devcraft", "service", "stop");

    private void Add(int pid, string path, params string[] arguments)
    {
        _table.Add(pid, 1, pid, Started);
        _table.Paths[pid] = path;
        _table.ArgumentLists[pid] = arguments;
    }

    private SweepResult Sweep(string executable = Service) =>
        new LeftoverSweeper(_table, new UnixLeftoverTerminator(_table), _time.Clock, Caller).Sweep(executable);

    private static string Describe(SweepResult result) => string.Join(", ", result.Processes.Select(p => $"{p.Pid} {p.Outcome}"));

    [Fact]
    public void Leftover_StopsGracefully()
    {
        Add(11, Service);

        var result = Sweep();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Graceful", Describe(result));
        Assert.Equal([(11, UnixSignals.Terminate)], _table.Signals);
    }

    [Fact]
    public void Leftover_IgnoresGracefulStop_IsForced()
    {
        Add(11, Service);
        _table.IgnoreTerm.Add(11);

        var result = Sweep();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Forced", Describe(result));
        Assert.Equal([(11, UnixSignals.Terminate), (11, UnixSignals.Kill)], _table.Signals);
        Assert.InRange(_time.Now.TotalSeconds, 10, 10.5);
    }

    [Theory]
    [InlineData("mcp")]
    [InlineData("MCP")]
    public void McpServer_Survives(string mode)
    {
        Add(11, Service);
        _table.IgnoreTerm.Add(11);
        Add(12, Service, mode, "--data", "x");
        _table.Processes[12] = _table.Processes[12] with { ParentPid = 11 };

        var result = Sweep();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Forced", Describe(result));
        Assert.DoesNotContain(_table.Signals, s => s.Pid == 12);
        Assert.Contains(12, _table.Processes.Keys);
    }

    [Fact]
    public void McpAsALaterArgument_IsNotAnMcpServer()
    {
        Add(11, Service, "--urls", "mcp");

        Assert.Equal("11 Graceful", Describe(Sweep()));
    }

    [Fact]
    public void OtherPrograms_AreNeverSignalled()
    {
        Add(20, "/usr/bin/python3", "-m", "http.server", "5517");
        Add(21, "/home/u/other/devcraft-service");
        Add(22, "/home/u/.DevCraft/devcraft");
        Add(23, "/home/u/.DevCraft/devcraft-service-helper");
        _table.CommandLines[20] = Service;
        Add(24, Service);
        _table.Processes[24] = _table.Processes[24] with { Uid = _table.CurrentUid + 1 };
        _table.Add(25, 1, 25, Started);
        Add(Caller, Service, "service", "stop");

        var result = Sweep();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(result.Processes);
        Assert.Empty(_table.Signals);
    }

    [Fact]
    public void CannotBeStopped_IsRemaining()
    {
        Add(11, Service);
        _table.Refuse.Add(11);

        var result = Sweep();

        Assert.False(result.Ok);
        Assert.Equal("11 Remaining", Describe(result));
        Assert.Contains("11", result.Error);
    }

    [Fact]
    public void UnreadableArguments_AreUnidentified_AndNotSignalled()
    {
        Add(11, Service);
        _table.ArgumentLists.Remove(11);
        Add(12, Service);

        var result = Sweep();

        Assert.False(result.Ok);
        Assert.Equal("11 Unidentified, 12 Graceful", Describe(result));
        Assert.Contains("11", result.Error);
        Assert.DoesNotContain("12", result.Error);
        Assert.DoesNotContain(_table.Signals, s => s.Pid == 11);
    }

    [Fact]
    public void ProcessThatEndedWhileBeingRead_IsNotReported()
    {
        Add(11, Service);
        _table.ArgumentLists.Remove(11);
        _table.OnArgumentRead = () => _table.Processes.Remove(11);

        var result = Sweep();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(result.Processes);
    }

    [Fact]
    public void UnusableProcessList_Fails()
    {
        Add(11, Service);
        _table.ListFails = true;

        var result = Sweep();

        Assert.False(result.Ok);
        Assert.Contains("process list", result.Error);
        Assert.Empty(_table.Signals);
    }

    [Fact]
    public void UnusableProcessListAfterSignalling_Fails()
    {
        Add(11, Service);
        _table.IgnoreTerm.Add(11);
        _time.At(1, () => _table.ListFails = true);

        var result = Sweep();

        Assert.False(result.Ok);
        Assert.Contains("process list", result.Error);
    }

    [Fact]
    public void ManyLeftovers_ShareOneWait()
    {
        for (var pid = 11; pid <= 15; pid++)
        {
            Add(pid, Service);
            _table.IgnoreTerm.Add(pid);
            _table.IgnoreKill.Add(pid);
        }

        var result = Sweep();

        Assert.Equal(5, result.Processes.Count(p => p.Outcome == SweepOutcome.Remaining));
        Assert.InRange(_time.Now.TotalSeconds, 15, 15.6);
        Assert.Equal([11, 12, 13, 14, 15], Assert.Single(_table.ArgumentReads));
    }

    [Fact]
    public void ReusedPid_IsNotSignalled()
    {
        Add(11, Service);
        _table.IgnoreTerm.Add(11);
        _time.At(3, () => _table.Processes[11] = _table.Processes[11] with { StartedAt = Started.AddMinutes(5) });
        _time.At(3, () => _table.Paths[11] = "/usr/bin/vim");

        var result = Sweep();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(_table.SignalledWith(UnixSignals.Kill));
        Assert.Equal("11 Graceful", Describe(result));
    }

    [Fact]
    public void LeftoverThatAppearsDuringTheSweep_IsRemaining()
    {
        Add(11, Service);
        _table.IgnoreTerm.Add(11);
        _time.At(2, () => Add(12, Service));
        _time.At(2, () => Add(13, Service, "mcp"));

        var result = Sweep();

        Assert.False(result.Ok);
        Assert.Equal("11 Forced, 12 Remaining", Describe(result));
        Assert.Equal([12, 13], _table.ArgumentReads[1].Order());
    }

    [Fact]
    public void ReplacedOrLinkedExecutable_StillMatches()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var real = Directory.CreateDirectory(Path.Combine(directory.Path, "real")).FullName;
        var link = Path.Combine(directory.Path, "link");
        Directory.CreateSymbolicLink(link, real);
        Add(11, Path.Combine(LinkedPath.Resolve(real), "devcraft-service"));

        Assert.Equal("11 Graceful", Describe(Sweep(Path.Combine(link, "devcraft-service"))));
    }
}
