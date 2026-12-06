using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Records each directive step call (into the shared call list, so the cycle order can be checked) and its context.</summary>
internal sealed class RecordingDirectiveProcessor(List<string> calls) : IManagerDirectiveProcessor
{
    public List<ManagerDirectiveCycleContext> Processed { get; } = [];

    public List<ManagerDirectiveCycleContext> Flushed { get; } = [];

    public Task ProcessAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken)
    {
        calls.Add("directives:process");
        Processed.Add(context);
        return Task.CompletedTask;
    }

    public Task FlushEventsAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken)
    {
        calls.Add("directives:flush");
        Flushed.Add(context);
        return Task.CompletedTask;
    }
}
