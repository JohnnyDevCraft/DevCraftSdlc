using DevCraft.Core.Secrets;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>An in-memory secret store that records every write and can be made unavailable.</summary>
public sealed class RecordingSecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public List<(string Name, string Value)> Writes { get; } = [];

    public bool Unavailable { get; set; }

    /// <summary>Called on every write with "store:name", for ordering assertions.</summary>
    public Action<string>? OnWrite { get; set; }

    public string? Get(string name)
    {
        lock (_values)
        {
            ThrowIfUnavailable();
            return _values.GetValueOrDefault(name);
        }
    }

    public void Set(string name, string value)
    {
        lock (_values)
        {
            ThrowIfUnavailable();
            Writes.Add((name, value));
            _values[name] = value;
        }

        OnWrite?.Invoke("store:" + name);
    }

    public void Delete(string name)
    {
        lock (_values)
        {
            ThrowIfUnavailable();
            _values.Remove(name);
        }
    }

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new SecretStoreException("The keychain is locked.");
        }
    }
}
