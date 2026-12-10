namespace DevCraft.Core.Announce;

/// <summary>
/// Who is changing data right now, carried ambiently (WI-140 R5.2, Analysis A6): the HTTP pipeline sets Operator, the run
/// callbacks AgentReport with the run and its cleaned announce text, the Manager executor Manager, the Trello watcher
/// Tracker, the loop Automation and the v1 import Silent. A value set on a context wins over the ambient one; with
/// neither, the origin is Automation.
/// </summary>
public sealed record ChangeScope(AnnounceOrigin Origin, Guid? RunId = null, string? AgentText = null)
{
    private static readonly AsyncLocal<ChangeScope?> Ambient = new();

    /// <summary>The ambient scope of the current asynchronous flow, or null.</summary>
    public static ChangeScope? Current => Ambient.Value;

    /// <summary>Sets the ambient scope until the returned handle is disposed.</summary>
    public static IDisposable Enter(ChangeScope scope)
    {
        var previous = Ambient.Value;
        Ambient.Value = scope;
        return new Restore(previous);
    }

    private sealed class Restore(ChangeScope? previous) : IDisposable
    {
        public void Dispose() => Ambient.Value = previous;
    }
}
