namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>What a refresh needs besides the stored refresh token: the Manager origin, its token URL, the public client ID and the installation key.</summary>
public sealed record ManagerTokenGrant(Uri Origin, Uri TokenUrl, string ClientId, Guid InstallationKey);
