using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Records each directive step call (into the shared call list, so the cycle order can be checked) and its context.</summary>
internal sealed class RecordingDirectiveProcessor(List<string> calls) : IManagerDirectiveProcessor
{
    public List<ManagerDirectiveCycleContext> Processed { get; } = [];

    public List<ManagerDirectiveCycleContext> Flushed { get; } = [];

    /// <summary>Optional work done as if a directive ran in this step (for example a status change).</summary>
    public Action? OnProcess { get; set; }

    public Task ProcessAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken)
    {
        calls.Add("directives:process");
        Processed.Add(context);
        OnProcess?.Invoke();
        return Task.CompletedTask;
    }

    public Task FlushEventsAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken)
    {
        calls.Add("directives:flush");
        Flushed.Add(context);
        return Task.CompletedTask;
    }
}
