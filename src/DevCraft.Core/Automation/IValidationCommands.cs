namespace DevCraft.Core.Automation;

/// <summary>What the loop needs to know about commands DevCraft runs for Build &amp; Test runs (WI-145 R34).</summary>
public interface IValidationCommands
{
    bool IsRunning(Guid runId);

    /// <summary>Stops the run's command, if any, without waiting for it.</summary>
    void Cancel(Guid runId, bool timedOut);
}
