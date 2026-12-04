using DevCraft.Cli.Situation;

namespace DevCraft.Cli.Tests.Beta12.Situation;

/// <summary>Never sleeps; records each wait and answers false (cancel) once <see cref="CancelAfter"/> waits have passed.</summary>
public sealed class FakeRunFollowWaiter : IRunFollowWaiter
{
    public int CancelAfter { get; init; } = int.MaxValue;

    public List<TimeSpan> Waits { get; } = [];

    public bool Wait(TimeSpan interval)
    {
        Waits.Add(interval);
        return Waits.Count <= CancelAfter;
    }
}
