using DevCraft.Core.Logging;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>Records every secret handed to the log redactor.</summary>
public sealed class RecordingLogSecrets : ILogSecretRegistry
{
    private readonly List<string> _secrets = [];

    public IReadOnlyList<string> Secrets
    {
        get
        {
            lock (_secrets)
            {
                return [.. _secrets];
            }
        }
    }

    public void Register(string secret)
    {
        lock (_secrets)
        {
            _secrets.Add(secret);
        }
    }
}
