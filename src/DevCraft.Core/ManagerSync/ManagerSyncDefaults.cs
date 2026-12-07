namespace DevCraft.Core.ManagerSync;

/// <summary>Fixed values of the Manager integration. The default origin is defined here and nowhere else (R2, C8).</summary>
public static class ManagerSyncDefaults
{
    /// <summary>The hosted DevCraft Manager, used while "Use default DevCraft Manager" is on.</summary>
    public const string DefaultOrigin = "https://manage.xelseor.com";

    public const int MinIntervalSeconds = 15;

    public const int MaxIntervalSeconds = 86_400;

    /// <summary>How many held records the status view lists; the total count is always given (R6).</summary>
    public const int HeldRecordListLimit = 50;
}
