using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Core.Tests;

public class SummaryLevelsTests
{
    [Fact]
    public void WeekMode_Order()
    {
        Assert.Equal([SummaryType.Weekly, SummaryType.Month, SummaryType.Quarterly, SummaryType.Annually], SummaryLevels.For(SituationSettings.Weeks));
        Assert.Null(SummaryLevels.SourceOf(SummaryType.Weekly, SituationSettings.Weeks));
        Assert.Equal(SummaryType.Weekly, SummaryLevels.SourceOf(SummaryType.Month, SituationSettings.Weeks));
        Assert.Equal(SummaryType.Month, SummaryLevels.SourceOf(SummaryType.Quarterly, SituationSettings.Weeks));
        Assert.Equal(SummaryType.Quarterly, SummaryLevels.SourceOf(SummaryType.Annually, SituationSettings.Weeks));
    }

    [Fact]
    public void SprintMode_Order()
    {
        Assert.Equal([SummaryType.Sprint, SummaryType.Quarterly, SummaryType.Annually], SummaryLevels.For(SituationSettings.Sprint));
        Assert.Null(SummaryLevels.SourceOf(SummaryType.Sprint, SituationSettings.Sprint));
        Assert.Equal(SummaryType.Sprint, SummaryLevels.SourceOf(SummaryType.Quarterly, SituationSettings.Sprint));
    }

    [Fact]
    public void LevelOutsideScale_IsNotValid()
    {
        Assert.False(SummaryLevels.IsValid(SummaryType.Month, SituationSettings.Sprint));
        Assert.False(SummaryLevels.IsValid(SummaryType.Daily, SituationSettings.Weeks));
        Assert.True(SummaryLevels.IsValid(SummaryType.Sprint, SituationSettings.Sprint));
    }
}

public class SummaryTests
{
    private sealed class Harness : IDisposable
    {
        public Harness()
        {
            Context = Directory.CreateContext();
            Options = new AutomationOptions { DataFolder = Directory.Path, ApiBaseUrl = "http://127.0.0.1:5517", ApiToken = "secret-token-value" };
            Options.BuiltInAgents = new BuiltInAgentChoice("Claude Code", "sonnet", "medium");
            Context.AgentSystems.Add(new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p", ModelArg = "--model", Active = true });
            Context.AgentSystems.Add(new AgentSystem { Name = "Codex", Executable = "codex", Arguments = "exec -", ModelArg = "-m", Active = true });
            Context.SaveChanges();
        }

        public TestDirectory Directory { get; } = new();
        public DevCraftDbContext Context { get; }
        public AutomationOptions Options { get; }
        public FakeClock Clock { get; } = new();
        public FakeAgentLauncher Launcher { get; } = new();

        public AutomationEngine Engine() =>
            new(Context, Options, Clock, Launcher, Launcher, new FakeGitInspector(), new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(Options));

        public SummaryStartResult Start(SummaryType level, string scale = SituationSettings.Weeks, BuiltInAgentChoice? agent = null) =>
            Engine().StartSummary(level, scale, agent);

        public SALogEntry Entry(string contents, DateTime date)
        {
            var entry = new SALogEntry { Contents = contents, LogDate = date };
            Context.SALogEntries.Add(entry);
            Context.SaveChanges();
            return entry;
        }

        public SummaryCompletion Complete(Guid runId, string contents) => new AgentRunReporter(Context, Clock).CompleteSummary(runId, contents);

        public void Dispose()
        {
            Context.Dispose();
            Directory.Dispose();
        }
    }

    private static readonly DateTime Monday = new(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StartSummary_NothingUnsummarized_NoAgentLaunched()
    {
        using var h = new Harness();

        var result = h.Start(SummaryType.Weekly);

        Assert.Equal(SummaryStartStatus.Nothing, result.Status);
        Assert.Empty(h.Launcher.Launches);
    }

    [Fact]
    public void StartSummary_Weekly_LaunchesSummaryAgentWithSourceLinks()
    {
        using var h = new Harness();
        var a = h.Entry("Met the platform team about the outage", Monday);
        var b = h.Entry("Shipped the board", Monday.AddDays(2));

        var result = h.Start(SummaryType.Weekly);

        Assert.Equal(SummaryStartStatus.Started, result.Status);
        var launch = Assert.Single(h.Launcher.Launches);
        Assert.Equal("Claude Code", launch.System.Name);
        var prompt = File.ReadAllText(launch.PromptFile);
        Assert.Contains($"/api/sa-log/{a.Id}", prompt);
        Assert.Contains($"/api/sa-log/{b.Id}", prompt);
        Assert.Contains($"/api/runs/{result.RunId}/summary", prompt);
        Assert.Equal(AgentRunKind.Summary, h.Context.AgentRuns.Single().Kind);
    }

    [Fact]
    public void SummaryPrompt_ContainsSourceLinks_NoInlinedContents_NoToken()
    {
        using var h = new Harness();
        h.Entry("Confidential salary discussion", Monday);

        h.Start(SummaryType.Weekly);

        var prompt = File.ReadAllText(h.Launcher.Launches.Single().PromptFile);
        Assert.DoesNotContain("Confidential salary discussion", prompt);
        Assert.DoesNotContain("secret-token-value", prompt);
        Assert.Contains("api-token", prompt);
    }

    [Fact]
    public void StartSummary_UsesSummaryAgentElseBuiltIn()
    {
        using var h = new Harness();
        h.Entry("one", Monday);

        h.Start(SummaryType.Weekly, agent: new BuiltInAgentChoice("Codex", "gpt-5", null));

        var launch = Assert.Single(h.Launcher.Launches);
        Assert.Equal("Codex", launch.System.Name);
        Assert.Equal("gpt-5", launch.Model);
    }

    [Fact]
    public void StartSummary_SameLevelOpen_Conflict()
    {
        using var h = new Harness();
        h.Entry("one", Monday);
        h.Start(SummaryType.Weekly);

        var second = h.Start(SummaryType.Weekly);

        Assert.Equal(SummaryStartStatus.Conflict, second.Status);
        Assert.Single(h.Launcher.Launches);
    }

    [Fact]
    public void StartSummary_LevelNotInScale_IsInvalid()
    {
        using var h = new Harness();
        h.Entry("one", Monday);

        Assert.Equal(SummaryStartStatus.Invalid, h.Start(SummaryType.Month, SituationSettings.Sprint).Status);
    }

    [Fact]
    public void SummaryCallback_CreatesSummaryLinksAllSourcesSetsCoveredRange()
    {
        using var h = new Harness();
        var a = h.Entry("one", Monday);
        var b = h.Entry("two", Monday.AddDays(3));
        var runId = h.Start(SummaryType.Weekly).RunId!.Value;

        var completion = h.Complete(runId, "# Week\nAll good.");

        Assert.True(completion.Ok, completion.Error);
        var summary = h.Context.LogSummaries.Single();
        Assert.Equal((SummaryType.Weekly, "# Week\nAll good."), (summary.SummaryType, summary.Contents));
        Assert.Equal((Monday, Monday.AddDays(3)), (summary.CoveredFrom, summary.CoveredTo));
        Assert.All(h.Context.SALogEntries.ToList(), e => Assert.Equal(summary.Id, e.SummaryId));
        var run = h.Context.AgentRuns.Single();
        Assert.True(run.Reported);
        Assert.Equal(AgentRunOutcome.Completed, run.Outcome);
        Assert.Equal(new[] { a.Id, b.Id }.Order(), completion.Linked.Order());
    }

    [Fact]
    public void SummaryCallback_Month_RollsUpParentlessWeeklies()
    {
        using var h = new Harness();
        var w1 = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "w1", CoveredFrom = Monday, CoveredTo = Monday.AddDays(4) };
        var w2 = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "w2", CoveredFrom = Monday.AddDays(7), CoveredTo = Monday.AddDays(11) };
        var month = new LogSummary { SummaryType = SummaryType.Month, Contents = "old month" };
        var done = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "done", Summary = month };
        h.Context.LogSummaries.AddRange(w1, w2, month, done);
        h.Context.SaveChanges();

        var start = h.Start(SummaryType.Month);
        var prompt = File.ReadAllText(h.Launcher.Launches.Single().PromptFile);
        h.Complete(start.RunId!.Value, "month summary");

        Assert.Contains($"/api/summaries/{w1.Id}", prompt);
        Assert.DoesNotContain($"/api/summaries/{done.Id}", prompt);
        var created = h.Context.LogSummaries.Single(s => s.Contents == "month summary");
        Assert.Equal((Monday, Monday.AddDays(11)), (created.CoveredFrom, created.CoveredTo));
        Assert.Equal(created.Id, h.Context.LogSummaries.Single(s => s.Id == w2.Id).SummaryId);
        Assert.Equal(month.Id, h.Context.LogSummaries.Single(s => s.Id == done.Id).SummaryId);
    }

    [Fact]
    public async Task SummaryRun_Fails_NoSummaryNoLinks()
    {
        using var h = new Harness();
        h.Entry("one", Monday);
        h.Start(SummaryType.Weekly);

        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        Assert.Empty(h.Context.LogSummaries);
        Assert.Null(h.Context.SALogEntries.Single().SummaryId);
        Assert.Equal(AgentRunOutcome.Failed, h.Context.AgentRuns.Single().Outcome);
    }

    [Fact]
    public void SummaryCallback_LinksOnlyCapturedIds_IgnoresEntriesAddedDuringRun()
    {
        using var h = new Harness();
        var captured = h.Entry("before", Monday);
        var runId = h.Start(SummaryType.Weekly).RunId!.Value;
        var later = h.Entry("during", Monday.AddDays(1));

        h.Complete(runId, "summary");

        Assert.NotNull(h.Context.SALogEntries.Single(e => e.Id == captured.Id).SummaryId);
        Assert.Null(h.Context.SALogEntries.Single(e => e.Id == later.Id).SummaryId);
    }

    [Fact]
    public void SummaryCallback_SkipsDeletedOrAlreadySummarizedSources_ReportsThem()
    {
        using var h = new Harness();
        var kept = h.Entry("kept", Monday);
        var deleted = h.Entry("deleted", Monday.AddDays(1));
        var taken = h.Entry("taken", Monday.AddDays(2));
        var runId = h.Start(SummaryType.Weekly).RunId!.Value;
        h.Context.SALogEntries.Remove(deleted);
        var other = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "other" };
        h.Context.LogSummaries.Add(other);
        taken.Summary = other;
        h.Context.SaveChanges();

        var completion = h.Complete(runId, "summary");

        Assert.True(completion.Ok);
        Assert.Equal([kept.Id], completion.Linked);
        Assert.Equal(new[] { deleted.Id, taken.Id }.Order(), completion.Skipped.Order());
        Assert.Equal(other.Id, h.Context.SALogEntries.Single(e => e.Id == taken.Id).SummaryId);
    }

    [Fact]
    public void SummaryCallback_NoCapturedSourcesRemain_FailsRun()
    {
        using var h = new Harness();
        var only = h.Entry("only", Monday);
        var runId = h.Start(SummaryType.Weekly).RunId!.Value;
        h.Context.SALogEntries.Remove(only);
        h.Context.SaveChanges();

        var completion = h.Complete(runId, "summary");

        Assert.False(completion.Ok);
        Assert.Empty(h.Context.LogSummaries);
        Assert.Equal(AgentRunOutcome.Failed, h.Context.AgentRuns.Single().Outcome);
    }

    [Fact]
    public void SummaryCallback_EmptyContents_Rejected()
    {
        using var h = new Harness();
        h.Entry("only", Monday);
        var runId = h.Start(SummaryType.Weekly).RunId!.Value;

        Assert.False(h.Complete(runId, "  ").Ok);
        Assert.False(h.Context.AgentRuns.Single().Reported);
    }
}
