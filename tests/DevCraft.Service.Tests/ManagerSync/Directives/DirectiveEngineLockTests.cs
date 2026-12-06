using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Service.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// Remote Move and Complete, which lock the engine inside the operation, never deadlock with the executor or the automation
/// tick (WI-128 TEST-139; A6, R30). Uses the service's real <see cref="TickCoordinator"/>.
/// </summary>
[Collection("Service")]
public class DirectiveEngineLockTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly DirectiveHarness _h = new(factory);

    [Fact]
    public async Task MoveAndCompleteDoNotDeadlock()
    {
        var moveUrl = "https://github.com/o/r/pull/" + Random.Shared.Next(1, 1_000_000);
        var completeUrl = "https://github.com/o/r/pull/" + Random.Shared.Next(1, 1_000_000);
        factory.Shell.PullRequests[moveUrl] = "OPEN";
        factory.Shell.PullRequests[completeUrl] = "MERGED";
        var moving = _h.SeedFeature(FeatureStatus.Implementation, moveUrl);
        var completing = _h.SeedFeature(FeatureStatus.Approval, completeUrl);
        var move = FakeDirectives.Feature(ManagerDirectiveTypes.MoveFeature, moving, targetStatus: "Approval");
        var complete = FakeDirectives.Feature(ManagerDirectiveTypes.CompleteFeature, completing);
        _h.Api.Pending.AddRange([move, complete]);
        var coordinator = _h.Services.GetRequiredService<TickCoordinator>();

        // Hold the engine lock, as a tick in progress would; start the directives and another tick behind it.
        var release = new TaskCompletionSource();
        var held = new TaskCompletionSource();
        var holder = coordinator.WithEngineAsync(async (_, _) =>
        {
            held.SetResult();
            await release.Task;
            return true;
        }, CancellationToken.None);
        await held.Task.WaitAsync(Limit);
        var directives = _h.Executor().ProcessAsync(_h.Context(), CancellationToken.None);
        var tick = coordinator.TickAsync(startup: false, CancellationToken.None);
        await Task.Delay(200);
        Assert.False(directives.IsCompleted, "The directives must wait for the engine lock held by the tick.");
        Assert.False(tick.IsCompleted, "A tick started meanwhile waits for the lock.");

        release.SetResult();
        await Task.WhenAll(holder, directives, tick).WaitAsync(Limit);

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, _h.Final(move.Id)!.NewStatus);
        Assert.Equal(ManagerSyncDirectiveStatus.Completed, _h.Final(complete.Id)!.NewStatus);
        Assert.Equal(FeatureStatus.Approval, _h.FeatureOf(moving).Status);
        Assert.Equal(FeatureStatus.Complete, _h.FeatureOf(completing).Status);
        Assert.NotNull(await tick);
    }

    [Fact]
    public void ExecutorAndRulesNeverHoldTheEngineLock()
    {
        // Only the shared operations take the lock (A6): neither the executor nor its rules can reach the coordinator.
        foreach (var type in new[] { typeof(ManagerDirectiveExecutor), typeof(ManagerDirectiveRules) })
        {
            var dependencies = type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType);
            Assert.DoesNotContain(typeof(TickCoordinator), dependencies);
        }
    }
}
