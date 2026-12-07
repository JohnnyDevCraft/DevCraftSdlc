namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Names of the Manager secrets in the OS secret store. The only place these names are built: the installation key is
/// part of the name so two installations under one OS user never share an entry (D2, A16).
/// </summary>
public static class ManagerSyncSecretNames
{
    public const string RefreshTokenPrefix = "manager.refresh-token.";

    /// <summary><c>manager.refresh-token.&lt;installation-key&gt;</c>, with the key as a lowercase GUID.</summary>
    public static string RefreshToken(Guid installationKey) => RefreshTokenPrefix + installationKey.ToString("D");
}
