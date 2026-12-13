using DevCraft.Core.Data;

namespace DevCraft.Core.Automation;

/// <summary>Runs one piece of work with the engine under the loop's lock. The lock is not re-entrant.</summary>
public interface IEngineGate
{
    Task<T> WithEngineAsync<T>(Func<AutomationEngine, DevCraftDbContext, T> action, CancellationToken cancellationToken);
}
