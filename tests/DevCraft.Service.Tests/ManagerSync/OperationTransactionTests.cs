using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// An operation's database writes and its <see cref="OperationContext.BeforeCommit"/> step commit together or not at all,
/// so a directive's effect and its journal entry cannot drift apart (WI-128 TASK-035, R30).
/// </summary>
[Collection("Service")]
public class OperationTransactionTests : IClassFixture<ScriptedShellServiceFactory>
{
    private const string HookRow = "journal stand-in";
    private readonly ScriptedShellServiceFactory _factory;

    public OperationTransactionTests(ScriptedShellServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private FeatureOperations Operations => _factory.Services.GetRequiredService<FeatureOperations>();

    private Guid Seed(FeatureStatus status) => _factory.WithDb(db =>
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var feature = new Feature
        {
            Name = "Tx", Status = status,
            Project = new Project { Name = "Tx" + suffix, RemoteRepoUrl = "https://example.test/t" },
            WorkItem = new WorkItem { Name = "Tx item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress },
        };
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    /// <summary>A hook that saves its own row (as the journal will) and then, optionally, fails.</summary>
    private static OperationContext Hooked(Guid featureId, bool fail) => OperationContext.Operator with
    {
        BeforeCommit = async (db, cancellationToken) =>
        {
            db.FeatureLogs.Add(new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Content = HookRow, LogDate = DateTime.UtcNow.AddDays(1) });
            await db.SaveChangesAsync(cancellationToken);
            if (fail)
            {
                throw new InvalidOperationException("journal write failed");
            }
        },
    };

    private (FeatureStatus Status, List<string?> Logs) StateOf(Guid featureId) => _factory.WithDb(db => (
        db.Features.Single(f => f.Id == featureId).Status,
        db.FeatureLogs.Where(l => l.FeatureId == featureId).Select(l => l.Content).ToList()));

    [Fact]
    public async Task BeforeCommitRollsBackWithEffect()
    {
        var id = Seed(FeatureStatus.Approval);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Operations.ReturnAsync(id, "fix the naming", Hooked(id, fail: true)));

        var (status, logs) = StateOf(id);
        Assert.Equal(FeatureStatus.Approval, status);
        Assert.Empty(logs);
    }

    [Fact]
    public async Task BeforeCommitRollsBackLockedMoveWithEffect()
    {
        var id = Seed(FeatureStatus.Implementation);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Operations.MoveAsync(id, FeatureStatus.Approval, confirmed: true, Hooked(id, fail: true)));

        var (status, logs) = StateOf(id);
        Assert.Equal(FeatureStatus.Implementation, status);
        Assert.Empty(logs);
    }

    [Fact]
    public async Task PassingBeforeCommitPersistsWithEffect()
    {
        var id = Seed(FeatureStatus.Approval);

        var result = await Operations.ReturnAsync(id, "fix the naming", Hooked(id, fail: false));

        Assert.True(result.Result.Ok);
        var (status, logs) = StateOf(id);
        Assert.Equal(FeatureStatus.Implementation, status);
        Assert.Equal(["fix the naming", HookRow], logs.Order().ToList());
    }

    [Fact]
    public async Task FailedRuleSkipsBeforeCommit()
    {
        var id = Seed(FeatureStatus.Planning);

        var result = await Operations.ReturnAsync(id, "fix the naming", Hooked(id, fail: true));

        Assert.False(result.Result.Ok);
        Assert.Empty(StateOf(id).Logs);
    }
}
