using System.Security.Cryptography;
using System.Text;
using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Mcp;

/// <summary>
/// Oversized GET bodies kept for generic continuation (WI-132 R5.6). One store per MCP server process, which is one
/// agent session. It is bounded by entries, bytes and age, evicts the oldest entry first, and holds only the body
/// snapshot, status and path: never the API token or request headers.
/// </summary>
public sealed class ContinuationStore(IClock clock)
{
    public const int MaxEntries = 4;
    public const long MaxBytes = 8L * 1024 * 1024;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly object _gate = new();
    private readonly LinkedList<(string Key, ContinuationEntry Entry)> _entries = new();

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Bytes held, counting two bytes per UTF-16 code unit of every body.</summary>
    public long TotalBytes
    {
        get
        {
            lock (_gate)
            {
                return _entries.Sum(e => Size(e.Entry));
            }
        }
    }

    /// <summary>Caches a body and returns its random 128-bit key.</summary>
    public string Add(string path, int status, string reason, string body)
    {
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var entry = new ContinuationEntry(path, status, reason, body, ContentRevision.Of(body), clock.UtcNow);
        lock (_gate)
        {
            Expire();
            _entries.AddLast((key, entry));
            while (_entries.Count > MaxEntries || (_entries.Count > 1 && _entries.Sum(e => Size(e.Entry)) > MaxBytes))
            {
                _entries.RemoveFirst();
            }
        }

        return key;
    }

    /// <summary>The entry for a key, or null when it is unknown, expired or evicted.</summary>
    public ContinuationEntry? Find(string key)
    {
        lock (_gate)
        {
            Expire();
            foreach (var (k, entry) in _entries)
            {
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(k), Encoding.ASCII.GetBytes(key)))
                {
                    return entry;
                }
            }

            return null;
        }
    }

    /// <summary>Everything the store holds, for tests that prove no secret is kept.</summary>
    internal string DumpForTests()
    {
        lock (_gate)
        {
            return string.Join("\n", _entries.Select(e => $"{e.Key} {e.Entry}"));
        }
    }

    private void Expire()
    {
        var now = clock.UtcNow;
        while (_entries.First is { } first && now - first.Value.Entry.CreatedAt > Lifetime)
        {
            _entries.RemoveFirst();
        }
    }

    private static long Size(ContinuationEntry entry) => entry.Body.Length * 2L;
}
