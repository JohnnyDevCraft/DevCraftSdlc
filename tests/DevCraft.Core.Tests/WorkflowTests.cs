using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

internal static class Seed
{
    public static (Project Project, WorkItem WorkItem, Feature Feature) Feature(
        DevCraftDbContext context,
        FeatureStatus status = FeatureStatus.Discovery,
        AutomationLevel automation = AutomationLevel.Full)
    {
        var project = new Project { Name = "P" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/p" };
        var number = context.WorkItems.Select(w => (int?)w.Number).Max() ?? 0;
        var workItem = new WorkItem
        {
            Name = "Item",
            Number = number + 1,
            Status = WorkItemStatus.InProgress,
            AutomationLevel = automation,
        };
        workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
        var feature = new Feature { Name = "F", Status = status, Project = project, WorkItem = workItem };
        context.Features.Add(feature);
        context.SaveChanges();
        return (project, workItem, feature);
    }
}

public class FeatureWorkflowTests
{
    [Fact]
    public void Advance_FromDiscovery_MovesToClarificationAndLogsComplete()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context);
        var workflow = new FeatureWorkflow(context, new FakeClock());

        var result = workflow.Advance(feature.Id, LogAuthor.Operator, "done");

        Assert.True(result.Ok);
        Assert.Equal(FeatureStatus.Clarification, context.Features.Single().Status);
        var log = context.FeatureLogs.Single();
        Assert.Equal(LogType.Complete, log.Type);
        Assert.Equal(FeatureStatus.Discovery, log.Status);
    }

    [Fact]
    public void Advance_FromImplementation_IsRejected()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Implementation);

        var result = new FeatureWorkflow(context, new FakeClock()).Advance(feature.Id, LogAuthor.Operator, null);

        Assert.False(result.Ok);
        Assert.Equal(FeatureStatus.Implementation, context.Features.Single().Status);
    }

    [Fact]
    public void Unblock_ReturnsToStatusOfLatestBlockEntry()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, workItem, feature) = Seed.Feature(context, FeatureStatus.Research);
        var clock = new FakeClock();
        var workflow = new FeatureWorkflow(context, clock);
        workflow.Block(feature.Id, LogAuthor.Operator, "first");
        workflow.Unblock(feature.Id, null);
        workflow.Advance(feature.Id, LogAuthor.Operator, null);
        clock.Advance(TimeSpan.FromMinutes(1));
        workflow.Block(feature.Id, LogAuthor.Operator, "need input");
        Assert.Equal(WorkItemStatus.Blocked, context.WorkItems.Single(w => w.Id == workItem.Id).Status);

        var result = workflow.Unblock(feature.Id, "here is the input");

        Assert.True(result.Ok);
        Assert.Equal(FeatureStatus.Planning, context.Features.Single().Status);
        Assert.Equal(WorkItemStatus.InProgress, context.WorkItems.Single().Status);
        Assert.Contains(context.FeatureLogs, l => l.Type == LogType.Comment && l.Content == "here is the input");
    }

    [Fact]
    public void Unblock_NotBlocked_IsRejected()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context);

        Assert.False(new FeatureWorkflow(context, new FakeClock()).Unblock(feature.Id, null).Ok);
    }

    [Fact]
    public void CompleteFromApproval_UnmergedPr_ReturnsWarningUntilConfirmed()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Approval);
        var workflow = new FeatureWorkflow(context, new FakeClock());

        var first = workflow.CompleteFromApproval(feature.Id, pullRequestMerged: false, confirmed: false);
        Assert.False(first.Ok);
        Assert.NotNull(first.Warning);
        Assert.Equal(FeatureStatus.Approval, context.Features.Single().Status);

        var second = workflow.CompleteFromApproval(feature.Id, pullRequestMerged: false, confirmed: true);
        Assert.True(second.Ok);
        Assert.Equal(FeatureStatus.Complete, context.Features.Single().Status);
        Assert.NotNull(context.Features.Single().CompleteDate);
        Assert.Equal(WorkItemStatus.Complete, context.WorkItems.Single().Status);
    }

    [Fact]
    public void ReturnToImplementation_FromApproval_AddsOperatorComment()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Approval);

        var result = new FeatureWorkflow(context, new FakeClock()).ReturnToImplementation(feature.Id, "fix the naming");

        Assert.True(result.Ok);
        Assert.Equal(FeatureStatus.Implementation, context.Features.Single().Status);
        var log = context.FeatureLogs.Single();
        Assert.Equal(LogType.Comment, log.Type);
        Assert.Null(log.AgentId);
        Assert.Equal("fix the naming", log.Content);
    }

    [Fact]
    public void Cancel_SetsCanceledAndLogs()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Research);

        var result = new FeatureWorkflow(context, new FakeClock()).Cancel(feature.Id);

        Assert.True(result.Ok);
        Assert.Equal(FeatureStatus.Canceled, context.Features.Single().Status);
        Assert.Equal(WorkItemStatus.Canceled, context.WorkItems.Single().Status);
        Assert.Single(context.FeatureLogs);
    }

    [Fact]
    public void Cancel_Complete_IsRejected()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Complete);

        Assert.False(new FeatureWorkflow(context, new FakeClock()).Cancel(feature.Id).Ok);
    }
}

public class WorkItemWorkflowTests
{
    [Fact]
    public void Create_AssignsNextNumber()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var workflow = new WorkItemWorkflow(context, new FakeClock());

        var first = workflow.Create(new WorkItem { Name = "A" });
        var second = workflow.Create(new WorkItem { Name = "B" });

        Assert.Equal(1, first.Number);
        Assert.Equal(2, second.Number);
        Assert.Equal("WI-2", second.TitleId);
        Assert.Equal(WorkItemStatus.Unapproved, second.Status);
    }

    [Fact]
    public void MarkReady_FromUnapproved_Succeeds_OtherwiseRejected()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var workflow = new WorkItemWorkflow(context, new FakeClock());
        var item = workflow.Create(new WorkItem { Name = "A" });
        var project = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        context.Projects.Add(project);
        context.SaveChanges();
        new WorkItemProjectWorkflow(context, new FakeClock()).Add(item.Id, project.Id, writes: true);

        Assert.True(workflow.MarkReady(item.Id).Ok);
        Assert.Equal(WorkItemStatus.Ready, context.WorkItems.Single().Status);
        Assert.False(workflow.MarkReady(item.Id).Ok);
    }

    [Fact]
    public void RollUp_AnyFeatureBlocked_WorkItemBlocked()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, workItem, _) = Seed.Feature(context, FeatureStatus.Blocked);
        context.Features.Add(new Feature { Name = "G", Status = FeatureStatus.Research, Project = project, WorkItem = workItem });
        context.SaveChanges();

        new WorkItemWorkflow(context, new FakeClock()).RollUp(workItem.Id);

        Assert.Equal(WorkItemStatus.Blocked, context.WorkItems.Single().Status);
    }

    [Fact]
    public void RollUp_AllCompleteOrCanceled_WorkItemClosed()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, workItem, _) = Seed.Feature(context, FeatureStatus.Complete);
        context.Features.Add(new Feature { Name = "G", Status = FeatureStatus.Canceled, Project = project, WorkItem = workItem });
        context.SaveChanges();

        new WorkItemWorkflow(context, new FakeClock()).RollUp(workItem.Id);

        var item = context.WorkItems.Single();
        Assert.Equal(WorkItemStatus.Complete, item.Status);
        Assert.NotNull(item.DateCompleted);
    }

    [Fact]
    public void Cancel_CancelsUnfinishedFeaturesOnly()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, workItem, _) = Seed.Feature(context, FeatureStatus.Complete);
        context.Features.Add(new Feature { Name = "G", Status = FeatureStatus.Research, Project = project, WorkItem = workItem });
        context.SaveChanges();

        var result = new WorkItemWorkflow(context, new FakeClock()).Cancel(workItem.Id);

        Assert.True(result.Ok);
        Assert.Equal(WorkItemStatus.Canceled, context.WorkItems.Single().Status);
        Assert.Contains(context.Features, f => f.Status == FeatureStatus.Complete);
        Assert.Contains(context.Features, f => f.Status == FeatureStatus.Canceled);
    }
}

public class AgentSelectorTests
{
    [Fact]
    public void Find_ProjectAgentWinsOverGlobal()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, _, feature) = Seed.Feature(context, FeatureStatus.Research);
        var system = new AgentSystem { Name = "Claude", Executable = "claude" };
        var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
        context.Agents.Add(new Agent { Name = "Global", System = system, Model = model, Status = FeatureStatus.Research });
        context.Agents.Add(new Agent { Name = "Local", System = system, Model = model, Status = FeatureStatus.Research, Project = project });
        context.Agents.Add(new Agent { Name = "Other", System = system, Model = model, Status = FeatureStatus.Planning });
        context.SaveChanges();

        var agent = AgentSelector.Find(context, feature);

        Assert.Equal("Local", agent!.Name);
    }

    [Fact]
    public void Find_NoProjectAgent_UsesGlobal_AndNoneReturnsNull()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Research);
        Assert.Null(AgentSelector.Find(context, feature));

        var system = new AgentSystem { Name = "Claude", Executable = "claude" };
        var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
        context.Agents.Add(new Agent { Name = "Global", System = system, Model = model, Status = FeatureStatus.Research });
        context.SaveChanges();

        Assert.Equal("Global", AgentSelector.Find(context, feature)!.Name);
    }
}

internal sealed class FakeClock : DevCraft.Core.IClock
{
    public DateTime UtcNow { get; private set; } = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    public void Advance(TimeSpan by) => UtcNow += by;
}
