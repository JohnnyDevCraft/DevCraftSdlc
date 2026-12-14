namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Shortens a name to Manager's limit counted in code points, as PHP's <c>mb_strlen</c> counts (WI-151 R23), ending it
/// with <see cref="Ellipsis"/>. A name within the limit is returned as it is.
/// </summary>
public static class ManagerNameLimit
{
    public const string Ellipsis = "…";

    public static string Shorten(string name, int max = ManagerSyncLimits.FeatureName)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
        if (name.Length <= max || name.EnumerateRunes().Count() <= max)
        {
            return name;
        }

        return string.Concat(name.EnumerateRunes().Take(max - 1)) + Ellipsis;
    }
}
