namespace DevCraft.Cli.Situation;

/// <summary>Waits between polls of a run the operator is following.</summary>
public interface IRunFollowWaiter
{
    /// <summary>Waits <paramref name="interval"/>; returns false when the operator cancelled following.</summary>
    bool Wait(TimeSpan interval);
}
