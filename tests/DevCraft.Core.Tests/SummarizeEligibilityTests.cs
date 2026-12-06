using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Core.Tests;

/// <summary>Records marked as summarized in Version 1 are never picked by summarize or linked by a callback (R7.11).</summary>
public sealed class SummarizeEligibilityTests : IDisposable
{
    private static readonly DateTime Monday = new(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
    private readonly TestDirectory _directory = new();
    private readonly DevCraftDbContext _context;
    private readonly AutomationOptions _options;
    private readonly FakeAgentLauncher _launcher = new();
    private readonly FakeClock _clock = new();

    public SummarizeEligibilityTests()
    {
        _context = _directory.CreateContext();
        _options = new AutomationOptions
        {
            DataFolder = _directory.Path,
            ApiBaseUrl = "http://127.0.0.1:5517",
            ApiToken = "secret-token-value",
            BuiltInAgents = new BuiltInAgentChoice("Claude Code", "sonnet", "medium"),
        };
        _context.AgentSystems.Add(new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p", ModelArg = "--model", Active = true });
        _context.SaveChanges();
    }

    [Fact]
    public void LegacyMarkedEntriesNeverSelected()
    {
        var open = Add(new SALogEntry { Contents = "open", LogDate = Monday });
        var legacy = Add(new SALogEntry { Contents = "legacy", LogDate = Monday, LegacySummarized = true });

        var start = Start(SummaryType.Weekly);

        Assert.Equal(SummaryStartStatus.Started, start.Status);
        Assert.Equal(1, start.Sources);
        var prompt = File.ReadAllText(_launcher.Launches.Single().PromptFile);
        Assert.Contains($"/api/sa-log/{open.Id}", prompt);
        Assert.DoesNotContain($"/api/sa-log/{legacy.Id}", prompt);
    }

    [Fact]
    public void LegacyMarkedEntriesOnly_NothingToSummarize()
    {
        Add(new SALogEntry { Contents = "legacy", LogDate = Monday, LegacySummarized = true });

        Assert.Equal(SummaryStartStatus.Nothing, Start(SummaryType.Weekly).Status);
        Assert.Empty(_launcher.Launches);
    }

    [Fact]
    public void LegacyMarkedSummariesNeverSelected()
    {
        var open = Add(new LogSummary { Contents = "w1", SummaryType = SummaryType.Weekly, DateCreated = Monday });
        var legacy = Add(new LogSummary { Contents = "w0", SummaryType = SummaryType.Weekly, DateCreated = Monday, LegacySummarized = true });

        var start = Start(SummaryType.Month);

        Assert.Equal(1, start.Sources);
        var prompt = File.ReadAllText(_launcher.Launches.Single().PromptFile);
        Assert.Contains($"/api/summaries/{open.Id}", prompt);
        Assert.DoesNotContain($"/api/summaries/{legacy.Id}", prompt);
    }

    [Fact]
    public void CallbackNeverLinksLegacyMarked()
    {
        var entry = Add(new SALogEntry { Contents = "kept", LogDate = Monday });
        var marked = Add(new SALogEntry { Contents = "marked during run", LogDate = Monday.AddDays(1) });
        var weekly = Add(new LogSummary { Contents = "w1", SummaryType = SummaryType.Weekly, DateCreated = Monday });
        var markedWeekly = Add(new LogSummary { Contents = "w2", SummaryType = SummaryType.Weekly, DateCreated = Monday.AddDays(7) });
        var entryRun = Start(SummaryType.Weekly).RunId!.Value;
        var weeklyRun = Start(SummaryType.Month).RunId!.Value;
        marked.LegacySummarized = true;
        markedWeekly.LegacySummarized = true;
        _context.SaveChanges();

        var reporter = new AgentRunReporter(_context, _clock);
        var entries = reporter.CompleteSummary(entryRun, "week");
        var summaries = reporter.CompleteSummary(weeklyRun, "month");

        Assert.True(entries.Ok, entries.Error);
        Assert.Equal([entry.Id], entries.Linked);
        Assert.Equal([marked.Id], entries.Skipped);
        Assert.Null(_context.SALogEntries.Single(e => e.Id == marked.Id).SummaryId);
        Assert.True(summaries.Ok, summaries.Error);
        Assert.Equal([weekly.Id], summaries.Linked);
        Assert.Null(_context.LogSummaries.Single(s => s.Id == markedWeekly.Id).SummaryId);
    }

    private SummaryStartResult Start(SummaryType level) =>
        new AutomationEngine(_context, _options, _clock, _launcher, _launcher, new FakeGitInspector(),
            new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(_options)).StartSummary(level, SituationSettings.Weeks, null);

    private T Add<T>(T row) where T : class
    {
        _context.Add(row);
        _context.SaveChanges();
        return row;
    }

    public void Dispose()
    {
        _context.Dispose();
        _directory.Dispose();
    }
}
