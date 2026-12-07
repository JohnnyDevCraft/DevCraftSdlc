namespace DevCraft.Core.ManagerSync;

/// <summary>Manager sync times are stored in UTC; SQLite reads them back without a kind, so they are marked UTC on the way out.</summary>
public static class ManagerSyncTime
{
    public static DateTime Utc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    public static DateTime? Utc(DateTime? value) => value is { } time ? Utc(time) : null;
}
