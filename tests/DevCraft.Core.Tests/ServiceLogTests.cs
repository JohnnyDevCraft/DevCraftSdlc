using DevCraft.Core.Configuration;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests;

public class ServiceLogWriterTests
{
    private static readonly DateTime Noon = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    private static ServiceLogWriter Writer(TestDirectory directory, LoggingSettings? settings = null, Func<DateTime>? now = null, params string[] secrets) =>
        new(directory.Path, () => settings ?? new LoggingSettings(), now ?? (() => Noon), secrets);

    private static ServiceLogEntry Entry(string message, LogLevel level = LogLevel.Information, DateTime? start = null) =>
        new(Guid.NewGuid(), start ?? Noon, null, level, "Test", "act", message);

    [Fact]
    public void Write_AppendsJsonLineToDailyFile()
    {
        using var directory = new TestDirectory();
        var writer = Writer(directory);

        writer.Write(Entry("one"));
        writer.Write(Entry("two"));

        var lines = File.ReadAllLines(Path.Combine(directory.Path, "service-2026-12-02.jsonl"));
        Assert.Equal(2, lines.Length);
        Assert.Contains("\"message\":\"one\"", lines[0]);
        Assert.Contains("\"level\":\"Information\"", lines[0]);
    }

    [Fact]
    public void Write_RollsOverAtSizeLimit()
    {
        using var directory = new TestDirectory();
        var writer = Writer(directory, new LoggingSettings { MaxFileSizeMb = 1 });
        var big = new string('x', 600_000);

        writer.Write(Entry(big));
        writer.Write(Entry(big));
        writer.Write(Entry("small"));

        Assert.True(File.Exists(Path.Combine(directory.Path, "service-2026-12-02.jsonl")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "service-2026-12-02-001.jsonl")));
    }

    [Fact]
    public void Write_BelowMinimumLevel_IsDropped()
    {
        using var directory = new TestDirectory();
        var writer = Writer(directory, new LoggingSettings { MinimumLevel = "Information" });

        writer.Write(Entry("trace", LogLevel.Trace));
        writer.Write(Entry("debug", LogLevel.Debug));

        Assert.False(File.Exists(Path.Combine(directory.Path, "service-2026-12-02.jsonl")));
    }

    [Fact]
    public void Purge_DeletesFilesOlderThanRetention()
    {
        using var directory = new TestDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "service-2026-11-01.jsonl"), "{}");
        File.WriteAllText(Path.Combine(directory.Path, "service-2026-11-20-001.jsonl"), "{}");
        File.WriteAllText(Path.Combine(directory.Path, "service-2026-11-30.jsonl"), "{}");
        File.WriteAllText(Path.Combine(directory.Path, "service.log"), "launchd");
        var writer = Writer(directory, new LoggingSettings { RetentionDays = 14 });

        writer.Purge();

        Assert.False(File.Exists(Path.Combine(directory.Path, "service-2026-11-01.jsonl")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "service-2026-11-20-001.jsonl")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "service-2026-11-30.jsonl")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "service.log")));
    }

    [Fact]
    public void Write_RedactsSecrets()
    {
        using var directory = new TestDirectory();
        var writer = Writer(directory, secrets: "supersecrettokenvalue1234567890ab");

        writer.Write(Entry("curl -H 'Authorization: Bearer supersecrettokenvalue1234567890ab' token=supersecrettokenvalue1234567890ab"));

        var text = File.ReadAllText(Path.Combine(directory.Path, "service-2026-12-02.jsonl"));
        Assert.DoesNotContain("supersecrettokenvalue1234567890ab", text);
    }

    [Fact]
    public void Begin_WritesOneEntryWithStartAndEnd()
    {
        using var directory = new TestDirectory();
        var clock = Noon;
        var writer = Writer(directory, now: () => clock);

        using (var scope = writer.Begin("Library", "import", "Importing"))
        {
            clock = Noon.AddSeconds(5);
            scope.Complete("Imported 3");
        }

        var entry = Assert.Single(new ServiceLogReader(directory.Path).Query(new ServiceLogQuery()).Items);
        Assert.Equal(Noon, entry.Start);
        Assert.Equal(Noon.AddSeconds(5), entry.End);
        Assert.Equal("Imported 3", entry.Message);
    }

    [Fact]
    public void Begin_Fail_WritesErrorWithException()
    {
        using var directory = new TestDirectory();
        var writer = Writer(directory);

        using (var scope = writer.Begin("Library", "import", "Importing"))
        {
            scope.Fail(new InvalidOperationException("boom"));
        }

        var entry = Assert.Single(new ServiceLogReader(directory.Path).Query(new ServiceLogQuery()).Items);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("boom", entry.Exception);
    }
}

public class ServiceLogRedactorTests
{
    [Theory]
    [InlineData("Authorization: Bearer abc.def-123", "abc.def-123")]
    [InlineData("header Bearer abcdefghijklmnop", "abcdefghijklmnop")]
    [InlineData("Server=x;User Id=sa;Password=Hunter2;", "Hunter2")]
    [InlineData("Server=x;Pwd=Hunter2;Database=y", "Hunter2")]
    [InlineData("Authorization: Basic dXNlcjpwYXNz", "dXNlcjpwYXNz")]
    public void Redacts_KnownSecretShapes(string input, string secret)
    {
        var result = ServiceLogRedactor.Redact(input, []);

        Assert.DoesNotContain(secret, result);
    }

    [Fact]
    public void Redacts_ApiTokenValue()
    {
        Assert.Equal("token is ***", ServiceLogRedactor.Redact("token is 0123456789abcdef0123456789abcdef", ["0123456789abcdef0123456789abcdef"]));
    }

    [Fact]
    public void Leaves_OrdinaryText()
    {
        Assert.Equal("Imported 3 skills", ServiceLogRedactor.Redact("Imported 3 skills", ["0123456789abcdef0123456789abcdef"]));
    }
}

public class ServiceLogReaderTests
{
    private static void Seed(TestDirectory directory)
    {
        var day1 = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var day2 = new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);
        var now = day1;
        var writer = new ServiceLogWriter(directory.Path, () => new LoggingSettings { MinimumLevel = "Trace" }, () => now, []);
        writer.Write(new ServiceLogEntry(Guid.NewGuid(), day1, day1.AddMinutes(1), LogLevel.Information, "Library", "import", "Imported skills"));
        now = day2;
        writer.Write(new ServiceLogEntry(Guid.NewGuid(), day2, day2.AddMinutes(3), LogLevel.Error, "Automation", "agent", "Agent failed",
            Agent: new AgentLogDetails("/bin/zsh", "claude -p", null, "/tmp", "/usr/bin", 127, false, "zsh: command not found: claude", null)));
        writer.Write(new ServiceLogEntry(Guid.NewGuid(), day2.AddHours(1), null, LogLevel.Warning, "Automation", "tick", "Tick errors"));
        writer.Write(new ServiceLogEntry(Guid.NewGuid(), day2.AddHours(2), day2.AddHours(2).AddMinutes(1), LogLevel.Debug, "Api", "put", "Saved settings"));
    }

    [Fact]
    public void Dates_NewestFirst()
    {
        using var directory = new TestDirectory();
        Seed(directory);

        Assert.Equal(["2026-12-02", "2026-12-01"], new ServiceLogReader(directory.Path).Dates());
    }

    [Fact]
    public void Query_DefaultsToNewestDate()
    {
        using var directory = new TestDirectory();
        Seed(directory);

        var page = new ServiceLogReader(directory.Path).Query(new ServiceLogQuery());

        Assert.Equal(3, page.Total);
    }

    [Fact]
    public void Query_FiltersByDate_Level_Contains()
    {
        using var directory = new TestDirectory();
        Seed(directory);
        var reader = new ServiceLogReader(directory.Path);

        Assert.Equal("Imported skills", Assert.Single(reader.Query(new ServiceLogQuery { Date = "2026-12-01" }).Items).Message);
        Assert.Equal("Tick errors", Assert.Single(reader.Query(new ServiceLogQuery { Level = LogLevel.Warning }).Items).Message);
        Assert.Equal("Agent failed", Assert.Single(reader.Query(new ServiceLogQuery { Contains = "COMMAND NOT FOUND" }).Items).Message);
    }

    [Fact]
    public void Query_FiltersByRangeAcrossFiles()
    {
        using var directory = new TestDirectory();
        Seed(directory);

        var page = new ServiceLogReader(directory.Path).Query(new ServiceLogQuery
        {
            From = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            To = new DateTime(2026, 12, 2, 9, 30, 0, DateTimeKind.Utc),
        });

        Assert.Equal(["Agent failed", "Imported skills"], page.Items.Select(i => i.Message));
    }

    [Fact]
    public void Query_SortsByEndWithNullsLast()
    {
        using var directory = new TestDirectory();
        Seed(directory);

        var asc = new ServiceLogReader(directory.Path).Query(new ServiceLogQuery { Sort = "end", Desc = false }).Items;
        var desc = new ServiceLogReader(directory.Path).Query(new ServiceLogQuery { Sort = "end", Desc = true }).Items;

        Assert.Null(asc[^1].End);
        Assert.Null(desc[^1].End);
        Assert.Equal("Agent failed", asc[0].Message);
    }

    [Fact]
    public void Query_SortsByLevelAndPages()
    {
        using var directory = new TestDirectory();
        Seed(directory);

        var page = new ServiceLogReader(directory.Path).Query(new ServiceLogQuery { Sort = "level", Desc = true, Page = 1, PageSize = 2 });

        Assert.Equal(3, page.Total);
        Assert.Equal(["Agent failed", "Tick errors"], page.Items.Select(i => i.Message));
    }

    [Fact]
    public void Query_NoLogFolder_ReturnsEmpty()
    {
        var page = new ServiceLogReader(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid())).Query(new ServiceLogQuery());

        Assert.Equal(0, page.Total);
    }
}
