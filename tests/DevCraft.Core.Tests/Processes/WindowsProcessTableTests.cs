using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.Processes;

/// <summary>Reading many command lines starts one helper, and a hung helper cannot hold the caller (WI-160 A5).</summary>
public sealed class WindowsProcessTableTests
{
    [Fact]
    public void Arguments_ForManyPids_RunsOneQuery()
    {
        var queries = new List<string>();
        IProcessTable table = new WindowsProcessTable((script, _) =>
        {
            queries.Add(script);
            return Task.FromResult<string?>("11|\"C:\\d\\devcraft-service.exe\" mcp\r\n12|C:\\d\\devcraft-service.exe\r\n13|\r\n");
        });

        var arguments = table.Arguments([11, 12, 13, 14]);

        var script = Assert.Single(queries);
        Assert.All(new[] { "ProcessId=11", "ProcessId=12", "ProcessId=13", "ProcessId=14" }, p => Assert.Contains(p, script));
        Assert.Equal(["mcp"], arguments[11]);
        Assert.Equal([], arguments[12]);
        Assert.Null(arguments[13]);
        Assert.Null(arguments[14]);
    }

    [Fact]
    public void Arguments_ForNoPids_RunsNoQuery()
    {
        IProcessTable table = new WindowsProcessTable((_, _) => throw new InvalidOperationException("no query expected"));

        Assert.Empty(table.Arguments([]));
    }

    [Fact]
    public void Arguments_WhenTheQueryNeverEnds_AreUnreadable_AndTheHelperIsCanceled()
    {
        var canceled = new ManualResetEventSlim();
        IProcessTable table = new WindowsProcessTable((_, token) =>
        {
            token.Register(canceled.Set);
            return new TaskCompletionSource<string?>().Task;
        }, TimeSpan.FromMilliseconds(200));

        var watch = Stopwatch.StartNew();
        var arguments = table.Arguments([11, 12]);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal(2, arguments.Count);
        Assert.All(arguments.Values, Assert.Null);
        Assert.True(canceled.IsSet);
        Assert.Equal(TimeSpan.FromSeconds(10), WindowsProcessTable.QueryLimit);
    }

    /// <summary>Starting PowerShell took more than the limit on a busy computer, so it is only the second choice.</summary>
    [Fact]
    public void Arguments_ReadNatively_NeedNoQuery()
    {
        IProcessTable table = new WindowsProcessTable(
            (_, _) => throw new InvalidOperationException("no query expected"),
            native: pid => pid == 11 ? "C:\\d\\devcraft-service.exe mcp" : "");

        var arguments = table.Arguments([11, 12]);

        Assert.Equal(["mcp"], arguments[11]);
        Assert.Null(arguments[12]);
    }

    [Fact]
    public void Arguments_NotReadableNatively_AreQueried()
    {
        var queries = new List<string>();
        IProcessTable table = new WindowsProcessTable(
            (script, _) =>
            {
                queries.Add(script);
                return Task.FromResult<string?>("12|C:\\d\\devcraft-service.exe mcp\r\n");
            },
            native: pid => pid == 11 ? "C:\\d\\devcraft-service.exe" : null);

        var arguments = table.Arguments([11, 12]);

        Assert.DoesNotContain("ProcessId=11", Assert.Single(queries));
        Assert.Equal([], arguments[11]);
        Assert.Equal(["mcp"], arguments[12]);
    }
}
