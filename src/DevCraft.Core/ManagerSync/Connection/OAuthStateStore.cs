using System.Security.Cryptography;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>Random, single-use OAuth <c>state</c> values that expire after <see cref="Lifetime"/> (R10, RFC 8252 section 8.9).</summary>
public sealed class OAuthStateStore(IClock clock)
{
    public static readonly TimeSpan Lifetime = ManagerOAuthDefaults.SignInLifetime;

    private readonly Dictionary<string, DateTime> _expiries = new(StringComparer.Ordinal);

    public string Create()
    {
        var state = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));
        lock (_expiries)
        {
            var now = clock.UtcNow;
            foreach (var stale in _expiries.Where(e => e.Value <= now).Select(e => e.Key).ToList())
            {
                _expiries.Remove(stale);
            }

            _expiries[state] = now + Lifetime;
        }

        return state;
    }

    /// <summary>True once for a state that was issued and has not expired; the state is spent either way.</summary>
    public bool TryConsume(string? state)
    {
        if (string.IsNullOrEmpty(state))
        {
            return false;
        }

        lock (_expiries)
        {
            return _expiries.Remove(state, out var expiry) && clock.UtcNow < expiry;
        }
    }
}
