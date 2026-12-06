using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

/// <summary>
/// Schema version 10 (2.0.0-beta.13) gives agent runs the attended flag, the durable session identity and the stop
/// state (Spec R1.6, R4.6, R5.1).
/// </summary>
public class SchemaUpgradeV10Tests
{
    private static readonly DateTime Started = new(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Upgrade_FromV9_AddsSessionColumns()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            SchemaShapes.ShapeAsVersion(context, 9);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var columns = SchemaShapes.Describe(context)["AgentRuns"].Split(',');
            foreach (var column in SchemaV10.AgentRunColumns.Select(c => c.Name))
            {
                Assert.Contains(column, columns);
            }

            var run = new AgentRun
            {
                Kind = AgentRunKind.Summary,
                StartedAt = Started,
                Attended = true,
                ProcessId = 4242,
                ProcessStartedAt = Started.AddSeconds(1),
                SessionId = 4242,
                TerminalId = "ptyxis",
                WindowHandle = "/dev/pts/4",
                StopRequestedAt = Started.AddMinutes(5),
                StopForcedAt = Started.AddMinutes(6),
                EndReason = AgentRunEndReason.Report,
            };
            context.AgentRuns.Add(run);
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var run = context.AgentRuns.Single();
            Assert.True(run.Attended);
            Assert.Equal(Started.AddSeconds(1), run.ProcessStartedAt);
            Assert.Equal(4242, run.SessionId);
            Assert.Equal("ptyxis", run.TerminalId);
            Assert.Equal("/dev/pts/4", run.WindowHandle);
            Assert.Equal(Started.AddMinutes(5), run.StopRequestedAt);
            Assert.Equal(Started.AddMinutes(6), run.StopForcedAt);
            Assert.Equal(AgentRunEndReason.Report, run.EndReason);
        }
    }

    [Fact]
    public void Upgrade_FromV9_CopiesInteractiveToAttended()
    {
        using var directory = new TestDirectory();
        Guid attendedId, unattendedId;
        using (var context = directory.CreateContext())
        {
            var attended = new AgentRun { Kind = AgentRunKind.Summary, StartedAt = Started, Interactive = true };
            var unattended = new AgentRun { Kind = AgentRunKind.Summary, StartedAt = Started, Interactive = false };
            context.AgentRuns.AddRange(attended, unattended);
            context.SaveChanges();
            attendedId = attended.Id;
            unattendedId = unattended.Id;
            SchemaShapes.ShapeAsVersion(context, 9);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            var attended = context.AgentRuns.Single(r => r.Id == attendedId);
            var unattended = context.AgentRuns.Single(r => r.Id == unattendedId);
            Assert.True(attended.Attended);
            Assert.False(unattended.Attended);
            Assert.All(new[] { attended, unattended }, run =>
            {
                Assert.Null(run.ProcessStartedAt);
                Assert.Null(run.SessionId);
                Assert.Null(run.TerminalId);
                Assert.Null(run.WindowHandle);
                Assert.Null(run.StopRequestedAt);
                Assert.Null(run.StopForcedAt);
                Assert.Null(run.EndReason);
            });
        }
    }

    [Fact]
    public void Upgrade_IsResumable_WhenSomeColumnsExist()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            SchemaShapes.ShapeAsVersion(context, 9);
            // An upgrade interrupted after the first column: it exists, the version still says 9.
            context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentRuns\" ADD COLUMN \"Attended\" INTEGER NOT NULL DEFAULT 0");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentRuns\" ADD COLUMN \"SessionId\" INTEGER NULL");
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
        }
    }

    [Fact]
    public void Upgrade_FromV9_MatchesFreshAgentRunsShape()
    {
        using var fresh = new TestDirectory();
        using var upgraded = new TestDirectory();
        using (var context = upgraded.CreateContext())
        {
            SchemaShapes.ShapeAsVersion(context, 9);
        }

        using (var context = upgraded.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using var freshContext = fresh.CreateContext();
        using var upgradedContext = upgraded.CreateContext();
        Assert.Equal(SchemaShapes.Describe(freshContext)["AgentRuns"], SchemaShapes.Describe(upgradedContext)["AgentRuns"]);
        Assert.Equal(SchemaShapes.ColumnTypes(freshContext, "AgentRuns"), SchemaShapes.ColumnTypes(upgradedContext, "AgentRuns"));
    }
}
