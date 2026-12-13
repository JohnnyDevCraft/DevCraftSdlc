using DevCraft.Core.Automation;
using DevCraft.Core.Data;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>The loop's lock over one harness; <see cref="Held"/> shows whether work runs under it.</summary>
internal sealed class HarnessGate(EngineHarness harness) : IEngineGate
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool Held => _gate.CurrentCount == 0;

    public async Task<T> WithEngineAsync<T>(Func<AutomationEngine, DevCraftDbContext, T> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return action(harness.Engine(), harness.Context);
        }
        finally
        {
            _gate.Release();
        }
    }
}
