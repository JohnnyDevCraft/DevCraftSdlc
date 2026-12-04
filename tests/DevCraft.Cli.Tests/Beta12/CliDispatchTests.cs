namespace DevCraft.Cli.Tests.Beta12;

public sealed class CliDispatchTests
{
    private sealed class RecordingHost : ICliHost
    {
        public List<string> Calls { get; } = [];

        public int RunMcp(IReadOnlyList<string> args) { Calls.Add("mcp"); return 0; }

        public int RunService(IReadOnlyList<string> args) { Calls.Add("service " + string.Join(' ', args)); return 0; }

        public int RunMigrate() { Calls.Add("migrate"); return 0; }

        public int RunList(string? category) { Calls.Add("list " + category); return 0; }

        public int RunFeature(IReadOnlyList<string> args) { Calls.Add("feature " + string.Join(' ', args)); return 0; }

        public int RunMerge(IReadOnlyList<string> args) { Calls.Add("merge"); return 0; }

        public int RunSelectAgent() { Calls.Add("select-agent"); return 0; }

        public int RunRepositoryRepair() { Calls.Add("repair"); return 0; }

        public int RunMenu() { Calls.Add("probe+menu"); return 0; }

        public void WriteError(string message) => Calls.Add("error " + message);
    }

    [Fact]
    public void McpSkipsHealthProbe()
    {
        var host = new RecordingHost();

        DevCraftCli.Run(["mcp", "--api", "x"], host);

        Assert.Equal(["mcp"], host.Calls.ToArray());
    }

    [Fact]
    public void ServiceCommandUnchanged()
    {
        var host = new RecordingHost();

        DevCraftCli.Run(["service", "status"], host);

        Assert.Equal(["service status"], host.Calls.ToArray());
    }

    [Fact]
    public void MigrateCommandUnchanged()
    {
        var host = new RecordingHost();

        DevCraftCli.Run(["migrate"], host);

        Assert.Equal(["migrate"], host.Calls.ToArray());
    }

    [Fact]
    public void ForceRunsRepairOnly()
    {
        var host = new RecordingHost();

        DevCraftCli.Run(["-force"], host);
        DevCraftCli.Run(["-force", "extra"], host);

        Assert.Equal("repair", host.Calls[0]);
        Assert.StartsWith("error", host.Calls[1]);
        Assert.DoesNotContain("probe+menu", host.Calls);
    }

    [Fact]
    public void NoArgumentsProbesThenOpensTheMenu()
    {
        var host = new RecordingHost();

        DevCraftCli.Run([], host);

        Assert.Equal(["probe+menu"], host.Calls.ToArray());
    }
}
