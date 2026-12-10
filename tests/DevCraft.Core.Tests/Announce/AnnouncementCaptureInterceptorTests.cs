using DevCraft.Core.Announce;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Committed facts are captured once, after commit, whoever wrote them (WI-140 R5.1, R5.3, R5.10).</summary>
public class AnnouncementCaptureInterceptorTests
{
    [Fact]
    public void FeatureStatusChange_NoTransaction_PublishesAfterSave()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        using var db = h.Context();

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
        db.SaveChanges();

        var fact = Assert.Single(h.Sink.Events);
        Assert.Equal(AnnouncementFact.StatusChange, fact.Fact);
        Assert.Equal((FeatureStatus?)FeatureStatus.Research, fact.FeatureFrom);
        Assert.Equal((FeatureStatus?)FeatureStatus.Planning, fact.FeatureTo);
        Assert.Equal(AnnounceOrigin.Automation, fact.Origin);
    }

    [Fact]
    public void FeatureCreated_PublishesWithNullOldStatus()
    {
        using var h = new CaptureHarness();

        h.Seed(FeatureStatus.Discovery);
        using var db = h.Context();
        var item = db.WorkItems.Single();
        db.Features.Add(new Feature { Name = "New", Status = FeatureStatus.Discovery, ProjectId = db.Projects.Single().Id, WorkItemId = item.Id });
        db.SaveChanges();

        var fact = Assert.Single(h.Sink.Events);
        Assert.Null(fact.FeatureFrom);
        Assert.Equal((FeatureStatus?)FeatureStatus.Discovery, fact.FeatureTo);
        Assert.Equal(item.Id, fact.WorkItemId);
    }

    [Fact]
    public void WorkItemStatusChange_Publishes()
    {
        using var h = new CaptureHarness();
        var (workItemId, _) = h.Seed();
        using var db = h.Context();

        db.WorkItems.Single(w => w.Id == workItemId).Status = WorkItemStatus.Blocked;
        db.SaveChanges();

        var fact = Assert.Single(h.Sink.Events);
        Assert.True(fact.IsWorkItemChange);
        Assert.Equal((WorkItemStatus?)WorkItemStatus.Blocked, fact.WorkItemTo);
    }

    [Fact]
    public void ChangeInsideTransaction_HeldUntilCommit()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        using var db = h.Context();
        using var transaction = db.Database.BeginTransaction();

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
        db.SaveChanges();
        Assert.Empty(h.Sink.Events);
        transaction.Commit();

        Assert.Single(h.Sink.Events);
    }

    [Fact]
    public void ChangeInsideTransaction_RolledBack_PublishesNothing()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        using var db = h.Context();
        using var transaction = db.Database.BeginTransaction();

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
        db.SaveChanges();
        transaction.Rollback();

        Assert.Empty(h.Sink.Events);
    }

    [Fact]
    public void ContextDisposedWithoutCommit_PublishesNothing()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();

        using (var db = h.Context())
        {
            var transaction = db.Database.BeginTransaction();
            db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
            db.SaveChanges();
            transaction.Dispose();
        }

        Assert.Empty(h.Sink.Events);
    }

    [Fact]
    public void SaveRetryAfterSequenceClash_CapturesOnce()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        using var db = h.Context(new ThrowOnceInterceptor());

        var feature = db.Features.Single(f => f.Id == featureId);
        feature.Status = FeatureStatus.Blocked;
        db.FeatureLogs.Add(new FeatureLog { FeatureId = featureId, Type = LogType.Block, Status = FeatureStatus.Research, Content = "Why?" });
        db.SaveChanges();

        Assert.Single(h.Sink.Events);
    }

    private static Guid AddRun(CaptureHarness h, Guid featureId, AgentRunKind kind)
    {
        using var db = h.Context();
        var run = new AgentRun { Kind = kind, FeatureId = featureId, Status = FeatureStatus.Research };
        db.AgentRuns.Add(run);
        db.SaveChanges();
        h.Sink.Events.Clear();
        return run.Id;
    }

    private static void Report(CaptureHarness h, Guid runId, AgentRunOutcome outcome)
    {
        using var db = h.Context();
        var run = db.AgentRuns.Single(r => r.Id == runId);
        run.Reported = true;
        run.Outcome = outcome;
        db.SaveChanges();
    }

    [Fact]
    public void RunReportedTrue_NonCanceled_PublishesReportAccepted()
    {
        using var h = new CaptureHarness();
        var (workItemId, featureId) = h.Seed();
        var runId = AddRun(h, featureId, AgentRunKind.Review);

        Report(h, runId, AgentRunOutcome.Completed);

        var fact = Assert.Single(h.Sink.Events);
        Assert.Equal(AnnouncementFact.ReportAccepted, fact.Fact);
        Assert.Equal(runId, fact.RunId);
        Assert.Equal(AgentRunKind.Review, fact.RunKind);
        Assert.Equal(workItemId, fact.WorkItemId);
    }

    [Fact]
    public void RunReportedTrue_Canceled_PublishesNothing()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        var runId = AddRun(h, featureId, AgentRunKind.StepAgent);

        Report(h, runId, AgentRunOutcome.Canceled);

        Assert.Empty(h.Sink.Events);
    }

    [Fact]
    public void SummaryRunReported_PublishesNothing()
    {
        using var h = new CaptureHarness();
        Guid runId;
        using (var db = h.Context())
        {
            var run = new AgentRun { Kind = AgentRunKind.Summary };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            runId = run.Id;
        }

        Report(h, runId, AgentRunOutcome.Completed);

        Assert.Empty(h.Sink.Events);
    }

    [Fact]
    public void ResolutionEscalatedAtSet_PublishesResolverEscalated()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed(FeatureStatus.Blocked);
        using var db = h.Context();

        db.Features.Single(f => f.Id == featureId).ResolutionEscalatedAt = DateTime.UtcNow;
        db.SaveChanges();

        Assert.Equal(AnnouncementFact.ResolverEscalated, Assert.Single(h.Sink.Events).Fact);
    }

    [Fact]
    public void EscalationReset_PublishesNothing()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed(FeatureStatus.Blocked);
        using (var db = h.Context())
        {
            db.Features.Single(f => f.Id == featureId).ResolutionEscalatedAt = DateTime.UtcNow;
            db.SaveChanges();
        }

        h.Sink.Events.Clear();
        using var again = h.Context();
        again.Features.Single(f => f.Id == featureId).ResolutionEscalatedAt = null;
        again.SaveChanges();

        Assert.Empty(h.Sink.Events);
    }

    [Fact]
    public void UnrelatedChanges_DocumentSaveOrLogEntry_PublishNothing()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        using var db = h.Context();

        db.FeatureDocs.Add(new FeatureDoc { FeatureId = featureId, Type = FileType.Spec, Contents = "# Spec" });
        db.FeatureLogs.Add(new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Research, Content = "progress" });
        db.Features.Single(f => f.Id == featureId).Name = "Renamed";
        db.SaveChanges();

        Assert.Empty(h.Sink.Events);
    }

    [Fact]
    public void SinkThrows_SaveStillSucceeds_ErrorLogged()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        h.Sink.Throw = true;
        using var db = h.Context();

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
        db.SaveChanges();

        using var check = h.Context();
        Assert.Equal(FeatureStatus.Planning, check.Features.Single(f => f.Id == featureId).Status);
        Assert.Contains(h.Log.Entries, e => e.Category == "Announce");
    }

    [Fact]
    public void ContextScope_WinsOverAmbient_AndCarriesRunAndText()
    {
        using var h = new CaptureHarness();
        var (_, featureId) = h.Seed();
        var runId = Guid.NewGuid();
        using var ambient = ChangeScope.Enter(new ChangeScope(AnnounceOrigin.Operator));
        using var db = h.Context();
        db.ChangeScope = new ChangeScope(AnnounceOrigin.AgentReport, runId, "I found two risks.");

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
        db.SaveChanges();

        var fact = Assert.Single(h.Sink.Events);
        Assert.Equal(AnnounceOrigin.AgentReport, fact.Origin);
        Assert.Equal(runId, fact.RunId);
        Assert.Equal("I found two risks.", fact.AgentText);
    }

    [Fact]
    public void WorkItemChangeSavedAfterItsFeatureChange_IsRollup()
    {
        using var h = new CaptureHarness();
        var (workItemId, featureId) = h.Seed();
        using var db = h.Context();

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Blocked;
        db.SaveChanges();
        db.WorkItems.Single(w => w.Id == workItemId).Status = WorkItemStatus.Blocked;
        db.SaveChanges();

        Assert.Equal(AnnounceOrigin.Rollup, h.Sink.Events.Single(e => e.IsWorkItemChange).Origin);
    }

    // PR #15 review S3: only the save right after the Feature change is its roll-up; a later direct change is spoken as such.
    [Fact]
    public void DirectWorkItemChangeInLaterSave_IsNotRollup()
    {
        using var h = new CaptureHarness();
        var (workItemId, featureId) = h.Seed();
        using var db = h.Context();
        db.ChangeScope = new ChangeScope(AnnounceOrigin.Operator);

        db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Planning;
        db.SaveChanges();
        db.Features.Single(f => f.Id == featureId).Name = "Renamed";
        db.SaveChanges();
        db.WorkItems.Single(w => w.Id == workItemId).Status = WorkItemStatus.Canceled;
        db.SaveChanges();

        Assert.Equal(AnnounceOrigin.Operator, h.Sink.Events.Single(e => e.IsWorkItemChange).Origin);
    }
}
