namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// One pending sign-in for the callback listener: the state to expect, what to do with the one matching callback
/// (returns true when the sign-in completed), what to do when nobody came back within <see cref="Lifetime"/>.
/// </summary>
public sealed record ManagerCallbackRegistration(
    string ExpectedState,
    Func<ManagerCallback, CancellationToken, Task<bool>> CompleteAsync,
    Func<Task> OnExpiredAsync,
    TimeSpan Lifetime)
{
    /// <summary>Never prints the state.</summary>
    public override string ToString() => $"ManagerCallbackRegistration {{ Lifetime = {Lifetime} }}";
}
