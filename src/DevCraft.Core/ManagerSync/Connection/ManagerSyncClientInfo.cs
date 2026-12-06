namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The versions this installation reports on register (at most 50 characters each, as Manager accepts).</summary>
public sealed record ManagerSyncClientInfo(string DevCraftVersion, string ServiceVersion)
{
    public const int VersionMaxLength = 50;

    /// <summary>The version without build metadata (<c>+sha</c>), cut to <see cref="VersionMaxLength"/>.</summary>
    public static string Clean(string? version)
    {
        var text = string.IsNullOrWhiteSpace(version) ? "unknown" : version.Split('+')[0].Trim();
        return text.Length > VersionMaxLength ? text[..VersionMaxLength] : text;
    }
}
