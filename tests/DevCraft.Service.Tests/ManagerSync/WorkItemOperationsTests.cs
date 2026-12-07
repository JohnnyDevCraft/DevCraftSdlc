using DevCraft.Core.Domain;
using DevCraft.Service.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>The shared Work Item operations give the same results and side effects as the endpoints did (WI-128 TASK-034, R27).</summary>
[Collection("Service")]
public class WorkItemOperationsTests : IClassFixture<ServiceFactory>
{
    private static readonly DateTime RaisedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc).AddTicks(1_234_560);
    private readonly ServiceFactory _factory;

    public WorkItemOperationsTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private WorkItemOperations Operations => _factory.Services.GetRequiredService<WorkItemOperations>();

    private Guid SeedItem(Action<WorkItem> arrange, bool linked = true) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = "Ops item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.Unapproved };
        arrange(item);
        if (linked)
        {
            item.Projects.Add(new WorkItemProject { Project = new Project { Name = "P" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/p" }, Writes = true });
        }

        db.WorkItems.Add(item);
        db.SaveChanges();
        return item.Id;
    });

    private WorkItem ItemOf(Guid id) => _factory.WithDb(db => db.WorkItems.Single(w => w.Id == id));

    [Fact]
    public async Task MarkReady_UnapprovedLinkedItem_BecomesReady()
    {
        var id = SeedItem(_ => { });

        var result = await Operations.MarkReadyAsync(id, OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.Equal(WorkItemStatus.Ready, ItemOf(id).Status);
    }

    [Fact]
    public async Task MarkReady_UnknownItem_FailsAsTheEndpointDid()
    {
        var result = await Operations.MarkReadyAsync(Guid.NewGuid(), OperationContext.Operator);

        Assert.Equal(OperationFailure.None, result.Failure);
        Assert.Equal("Only an Unapproved Work Item can be marked Ready.", result.Result.Error);
    }

    [Fact]
    public async Task RerunInit_WaitingItem_DiscardsPlanAndError()
    {
        var id = SeedItem(i =>
        {
            i.Status = WorkItemStatus.Ready;
            i.InitPlan = "{}";
            i.SetError("No Repo Group fits.", RaisedAt);
        });

        var result = await Operations.RerunInitAsync(id, OperationContext.Operator);

        Assert.True(result.Result.Ok);
        var item = ItemOf(id);
        Assert.Null(item.InitPlan);
        Assert.Null(item.LastError);
    }

    [Fact]
    public async Task DismissError_MatchingTimestamp_Dismisses()
    {
        var id = SeedItem(i => i.SetError("WorkInit failed: boom", RaisedAt));

        var result = await Operations.DismissErrorAsync(id, RaisedAt, OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.True(ItemOf(id).LastErrorDismissed);
    }

    [Fact]
    public async Task DismissError_UnknownItem_IsNotFound()
    {
        var result = await Operations.DismissErrorAsync(Guid.NewGuid(), RaisedAt, OperationContext.Operator);

        Assert.Equal(OperationFailure.NotFound, result.Failure);
        Assert.Equal("Work Item not found.", result.Result.Error);
    }
}
