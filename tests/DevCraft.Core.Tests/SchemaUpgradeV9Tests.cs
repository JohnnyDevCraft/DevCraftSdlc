using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Core.Tests;

/// <summary>Schema version 9 adds the legacy-summarized marker to log entries and summaries (R7.11, R9.7).</summary>
public class SchemaUpgradeV9Tests
{
    [Fact]
    public void UpgradeFromV8KeepsDataAndAddsMarker()
    {
        using var directory = new TestDirectory();
        Guid entryId, weeklyId;
        using (var context = directory.CreateContext())
        {
            (entryId, weeklyId) = SchemaUpgradeSeed.Representative(context);
            SchemaShapes.ShapeAsVersion(context, 8);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var entry = context.SALogEntries.Single();
            Assert.Equal(entryId, entry.Id);
            Assert.Equal("Met the platform team", entry.Contents);
            Assert.False(entry.LegacySummarized);
            var weekly = context.LogSummaries.Single();
            Assert.Equal(weeklyId, weekly.Id);
            Assert.Equal("Week one", weekly.Contents);
            Assert.False(weekly.LegacySummarized);

            var options = new AutomationOptions
            {
                DataFolder = directory.Path,
                ApiBaseUrl = "http://127.0.0.1:5517",
                ApiToken = "secret-token-value",
                BuiltInAgents = new BuiltInAgentChoice("Claude Code", "sonnet", "medium"),
            };
            var system = context.AgentSystems.Single();
            system.ModelArg = "--model";
            system.Active = true;
            context.SaveChanges();
            var engine = new AutomationEngine(context, options, new FakeClock(), new FakeAgentLauncher(), new FakeAgentLauncher(), new FakeGitInspector(),
                new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(options));

            var weeklyRun = engine.StartSummary(SummaryType.Weekly, SituationSettings.Weeks, null);
            var monthRun = engine.StartSummary(SummaryType.Month, SituationSettings.Weeks, null);

            Assert.Equal(SummaryStartStatus.Started, weeklyRun.Status);
            Assert.Equal(1, weeklyRun.Sources);
            Assert.Equal(SummaryStartStatus.Started, monthRun.Status);
            Assert.Equal(1, monthRun.Sources);
        }
    }
}
