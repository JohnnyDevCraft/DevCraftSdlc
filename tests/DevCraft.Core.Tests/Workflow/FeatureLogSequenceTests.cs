using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>WI-132 TASK-060: every log entry gets a per-Feature sequence and microsecond dates that strictly increase.</summary>
public class FeatureLogSequenceTests
{
    [Fact]
    public void SequenceIncrementsPerFeature()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var clock = new FakeClock();
        var (_, _, a) = Seed.Feature(context);
        var (_, _, b) = Seed.Feature(context);
        var workflow = new FeatureWorkflow(context, clock);

        foreach (var feature in new[] { a, b, a, a, b })
        {
            workflow.Comment(feature.Id, LogAuthor.Operator, "note");
        }

        Assert.Equal([1L, 2L, 3L], context.FeatureLogs.Where(l => l.FeatureId == a.Id).OrderBy(l => l.Sequence).Select(l => l.Sequence));
        Assert.Equal([1L, 2L], context.FeatureLogs.Where(l => l.FeatureId == b.Id).OrderBy(l => l.Sequence).Select(l => l.Sequence));
    }

    [Fact]
    public void DatesStrictlyIncreaseAtMicrosecondPrecision()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var clock = new FakeClock();
        clock.Advance(TimeSpan.FromTicks(7)); // sub-microsecond part that must be dropped
        var (_, _, feature) = Seed.Feature(context);
        var workflow = new FeatureWorkflow(context, clock);

        for (var i = 0; i < 3; i++)
        {
            workflow.Comment(feature.Id, LogAuthor.Operator, $"note {i}");
        }

        var dates = context.FeatureLogs.OrderBy(l => l.Sequence).Select(l => l.LogDate!.Value).ToList();
        Assert.All(dates, d => Assert.Equal(0, d.Ticks % 10));
        Assert.True(dates[0] < dates[1] && dates[1] < dates[2]);
        Assert.Equal(TimeSpan.FromTicks(10), dates[1] - dates[0]);
    }

    [Fact]
    public void ConcurrentAppendRetriesOnDuplicateSequence()
    {
        using var directory = new TestDirectory();
        Guid featureId;
        using (var setup = directory.CreateContext())
        {
            featureId = Seed.Feature(setup).Feature.Id;
        }

        using var context = directory.CreateContext();
        var raced = false;
        context.SavingChanges += (_, _) =>
        {
            if (raced)
            {
                return;
            }

            raced = true;
            using var other = directory.CreateContext();
            other.FeatureLogs.Add(new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Discovery, Content = "other writer" });
            other.SaveChanges();
        };

        new FeatureWorkflow(context, new FakeClock()).Comment(featureId, LogAuthor.Operator, "mine");

        using var check = directory.CreateContext();
        var logs = check.FeatureLogs.Where(l => l.FeatureId == featureId).OrderBy(l => l.Sequence).ToList();
        Assert.Equal(["other writer", "mine"], logs.Select(l => l.Content));
        Assert.Equal([1L, 2L], logs.Select(l => l.Sequence));
    }
}
