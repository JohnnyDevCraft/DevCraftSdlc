using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>The dismiss rule lives in the workflow so the API and the directive executor share it (WI-128 TASK-031, R28).</summary>
public class WorkItemDismissRuleTests : IDisposable
{
    private static readonly DateTime RaisedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc).AddTicks(1_234_560);

    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;

    public WorkItemDismissRuleTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private WorkItemWorkflow Workflow => new(_db, new FakeClock());

    private WorkItem Item(string? error = null)
    {
        var item = new WorkItem { Name = "Failing item", Number = 1, Status = WorkItemStatus.Unapproved };
        if (error is not null)
        {
            item.SetError(error, RaisedAt);
        }

        _db.WorkItems.Add(item);
        _db.SaveChanges();
        return item;
    }

    [Fact]
    public void DismissError_NoError_IsRejected()
    {
        var item = Item();

        var result = Workflow.DismissError(item.Id, RaisedAt);

        Assert.False(result.Ok);
        Assert.Equal("There is no error to dismiss.", result.Error);
    }

    [Fact]
    public void DismissError_TimestampMismatch_IsRejectedAndKeepsError()
    {
        var item = Item("WorkInit failed: boom");

        var result = Workflow.DismissError(item.Id, RaisedAt.AddSeconds(-1));

        Assert.False(result.Ok);
        Assert.Equal("A newer error has been raised. Reload to see it.", result.Error);
        _db.ChangeTracker.Clear();
        Assert.False(_db.WorkItems.Single(w => w.Id == item.Id).LastErrorDismissed);
    }

    [Fact]
    public void DismissError_MatchingTimestamp_ClearsError()
    {
        var item = Item("WorkInit failed: boom");

        var result = Workflow.DismissError(item.Id, RaisedAt);

        Assert.True(result.Ok);
        _db.ChangeTracker.Clear();
        var saved = _db.WorkItems.Single(w => w.Id == item.Id);
        Assert.True(saved.LastErrorDismissed);
        Assert.Equal("WorkInit failed: boom", saved.LastError);
    }
}
