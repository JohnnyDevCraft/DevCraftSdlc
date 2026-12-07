using DevCraft.Core.Secrets;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>Protected storage that is not there (headless Linux without a keyring): every call fails, and writes are counted.</summary>
public sealed class UnavailableSecretStore : ISecretStore
{
    public int WriteAttempts { get; private set; }

    public string? Get(string name) => throw new SecretStoreException("The Secret Service is not available.");

    public void Set(string name, string value)
    {
        WriteAttempts++;
        throw new SecretStoreException("The Secret Service is not available.");
    }

    public void Delete(string name) => throw new SecretStoreException("The Secret Service is not available.");
}
