using System.Security.Cryptography;
using System.Text;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// The rules of the sign-in callback, shared by every listener (RFC 8252 section 8.9): a callback whose state does not
/// match is refused and nothing is exchanged; the first matching callback is handed on once; any later one is refused.
/// </summary>
public sealed class ManagerCallbackGate(ManagerCallbackRegistration registration)
{
    private int _handled;

    /// <summary>True once the matching callback has arrived.</summary>
    public bool Handled => Volatile.Read(ref _handled) == 1;

    public async Task<ManagerCallbackReply> HandleAsync(string? state, string? code, string? error, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(state) || !SameState(state, registration.ExpectedState))
        {
            return ManagerCallbackReply.WrongState;
        }

        if (Interlocked.Exchange(ref _handled, 1) == 1)
        {
            return ManagerCallbackReply.AlreadyHandled;
        }

        var completed = await registration.CompleteAsync(new ManagerCallback(state, code, error), cancellationToken);
        return completed ? ManagerCallbackReply.Completed : ManagerCallbackReply.Failed;
    }

    private static bool SameState(string actual, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(expected));
}
