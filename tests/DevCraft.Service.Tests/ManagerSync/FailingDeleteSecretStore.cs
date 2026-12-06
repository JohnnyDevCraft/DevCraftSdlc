using DevCraft.Core.Secrets;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>A keychain that reads and writes through <paramref name="inner"/> but refuses every delete.</summary>
public sealed class FailingDeleteSecretStore(TestSecretStore inner) : ISecretStore
{
    public string? Get(string name) => inner.Get(name);

    public void Set(string name, string value) => inner.Set(name, value);

    public void Delete(string name) => throw new SecretStoreException("keychain unavailable");
}
