namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Manager's length limits for synced records, from its <c>*Applier::rules()</c> and <c>config/devcraft.php</c> (Research
/// T1). String limits count characters (Laravel <c>max</c> on a string is <c>mb_strlen</c>); the document limit counts
/// UTF-8 bytes.
/// </summary>
public static class ManagerSyncLimits
{
    public const int ProjectName = 400;
    public const int RemoteRepoUrl = 2048;
    public const int RepoGroupName = 255;
    public const int FolderName = 255;
    public const int WorkItemName = 400;
    public const int ExternalId = 255;
    public const int ExternalUrl = 2048;
    public const int FeatureName = 400;
    public const int Branch = 512;
    public const int PullRequestUrl = 2048;

    /// <summary>Manager's default <c>DEVCRAFT_SYNC_MAX_DOCUMENT_BYTES</c>, 5 MiB.</summary>
    public const int MaxDocumentBytes = 5 * 1024 * 1024;
}
