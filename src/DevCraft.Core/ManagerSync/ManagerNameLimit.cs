namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Shortens a name to Manager's limit counted in code points, as PHP's <c>mb_strlen</c> counts (WI-151 R23), ending it
/// with <see cref="Ellipsis"/>. A name within the limit is returned as it is.
/// </summary>
/// <remarks>
/// It cuts at a code point (rune) boundary, not a grapheme boundary, so an emoji ZWJ sequence or a base letter with a
/// combining mark can be split just before the ellipsis. Manager accepts that and the stored name is never changed, so it
/// is left as it is (code review N5).
/// </remarks>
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
