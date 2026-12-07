namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>Placeholder directive step that does nothing; replaced by the Phase 10 executor.</summary>
public sealed class NoOpManagerDirectiveProcessor : IManagerDirectiveProcessor
{
    public Task ProcessAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task FlushEventsAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken) => Task.CompletedTask;
}
