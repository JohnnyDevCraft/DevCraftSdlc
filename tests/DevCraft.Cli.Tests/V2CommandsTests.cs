using DevCraft.Cli;
using DevCraft.Core.Data;
using DevCraft.Core.ServiceControl;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Cli.Tests;

public class V2CommandsTests
{
    private sealed class FakeManager : IServiceManager
    {
        public List<string> Calls { get; } = [];
        public ServiceState State { get; set; } = ServiceState.Stopped;
        public ServiceResult Next { get; set; } = ServiceResult.Success;

        public ServiceResult Install() { Calls.Add("install"); return Next; }
        public ServiceResult Uninstall() { Calls.Add("uninstall"); return Next; }
        public ServiceResult Start() { Calls.Add("start"); return Next; }
        public ServiceResult Stop() { Calls.Add("stop"); return Next; }
        public ServiceStatus Status() { Calls.Add("status"); return new ServiceStatus(State); }
    }

    [Theory]
    [InlineData("install")]
    [InlineData("uninstall")]
    [InlineData("start")]
    [InlineData("stop")]
    public void Service_Verb_CallsManager(string verb)
    {
        var manager = new FakeManager();
        var output = new StringWriter();

        var code = V2Commands.Service([verb], manager, output);

        Assert.Equal(0, code);
        Assert.Equal([verb], manager.Calls);
    }

    [Fact]
    public void Service_StatusJson_PrintsState()
    {
        var manager = new FakeManager { State = ServiceState.Running };
        var output = new StringWriter();

        V2Commands.Service(["status", "--json"], manager, output);

        Assert.Contains("\"state\":\"Running\"", output.ToString());
    }

    [Fact]
    public void Service_Failure_ReturnsNonZeroWithReason()
    {
        var manager = new FakeManager { Next = ServiceResult.Fail("launchctl bootstrap failed: denied") };
        var output = new StringWriter();

        var code = V2Commands.Service(["start", "--json"], manager, output);

        Assert.Equal(1, code);
        Assert.Contains("denied", output.ToString());
    }

    private static readonly ServiceResult Swept = ServiceResult.Success with
    {
        Swept = [new SweptProcess(62409, SweepOutcome.Forced), new SweptProcess(62410, SweepOutcome.Graceful)],
        Note = "A note.",
    };

    private static string[] Lines(StringWriter output) => output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>WI-160 TEST-060.</summary>
    [Fact]
    public void Stop_PrintsEachSweptPid()
    {
        var output = new StringWriter();

        Assert.Equal(0, V2Commands.Service(["stop"], new FakeManager { Next = Swept }, output));

        Assert.Equal(
            [
                "Stopped leftover devcraft-service process 62409 (forced).",
                "Stopped leftover devcraft-service process 62410.",
                "A note.",
                "Done: service stop.",
            ],
            Lines(output));
    }

    [Fact]
    public void Stop_Json_ListsEachSweptPid()
    {
        var output = new StringWriter();

        Assert.Equal(0, V2Commands.Service(["stop", "--json"], new FakeManager { Next = Swept }, output));

        Assert.Equal(
            """{"ok":true,"error":null,"state":"Stopped","swept":[{"pid":62409,"outcome":"Forced"},{"pid":62410,"outcome":"Graceful"}],"note":"A note."}""",
            Assert.Single(Lines(output)));
    }

    [Fact]
    public void Stop_Remaining_ExitsOneAndNamesPid()
    {
        var output = new StringWriter();
        var failed = ServiceResult.Fail("devcraft-service is still running (PID 62409).") with { Swept = [new SweptProcess(62409, SweepOutcome.Remaining)] };

        Assert.Equal(1, V2Commands.Service(["stop"], new FakeManager { Next = failed }, output));

        Assert.Contains("62409", Assert.Single(Lines(output)));
    }

    [Fact]
    public void Stop_NothingToStop_ExitsZero()
    {
        var output = new StringWriter();

        Assert.Equal(0, V2Commands.Service(["stop"], new FakeManager { Next = ServiceResult.Success with { Note = "There was nothing to stop." } }, output));

        Assert.Contains("nothing to stop", output.ToString());
    }

    /// <summary>WI-160 TASK-064: a failed install says where to look.</summary>
    [Theory]
    [InlineData("install", true)]
    [InlineData("start", false)]
    public void FailedInstall_NamesTheLog(string verb, bool named)
    {
        var output = new StringWriter();

        Assert.Equal(1, V2Commands.Service([verb], new FakeManager { Next = ServiceResult.Fail("no") }, output, dataFolder: "/data"));

        Assert.Equal(named, output.ToString().Contains(ServiceLogLocation.Describe("/data")));
        Assert.Equal(named, output.ToString().Contains("DEVCRAFT_NO_SERVICE"));
    }

    [Fact]
    public void Service_UnknownVerb_PrintsUsage()
    {
        var output = new StringWriter();

        var code = V2Commands.Service(["dance"], new FakeManager(), output);

        Assert.Equal(2, code);
        Assert.Contains("devcraft service install|uninstall|start|stop|status", output.ToString());
    }

    [Fact]
    public void Migrate_UpgradeFails_PrintsOneLineReturns1AndSkipsV1Import()
    {
        using var root = new TestDirectory();
        var dataFolder = Path.Combine(root.Path, "data");
        var profile = Path.Combine(root.Path, "profile");
        Directory.CreateDirectory(dataFolder);
        Directory.CreateDirectory(Path.Combine(profile, "features"));
        var appConfigPath = Path.Combine(root.Path, "AppConfig.json");
        File.WriteAllText(appConfigPath, System.Text.Json.JsonSerializer.Serialize(new { DataFolder = dataFolder }));
        var options = new DbContextOptionsBuilder<DevCraftDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataFolder, "devcraft.db")};Pooling=False")
            .Options;
        using (var db = new DevCraftDbContext(options))
        {
            // A version 4 database whose version 5 column step cannot run.
            db.Database.EnsureCreated();
            db.Database.ExecuteSqlRaw("DROP TABLE \"WorkItemProjects\"");
            db.Database.ExecuteSqlRaw("INSERT INTO \"SchemaInfo\" (\"Id\", \"Version\", \"CreatedAt\") VALUES (1, 4, '2026-12-01 00:00:00')");
        }

        var output = new StringWriter();
        var code = V2Commands.Migrate(profile, output, appConfigPath);

        Assert.Equal(1, code);
        var line = Assert.Single(output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith($"Database upgrade from schema version 4 to {DatabaseInitializer.CurrentSchemaVersion} failed at columns for version 5:", line);
        Assert.False(Directory.Exists(Path.Combine(profile, "backups")));
    }
}
