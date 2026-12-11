namespace DevCraft.Core.Automation;

/// <summary>
/// The texts of a Repo Group's manual hold (WI-143 R4.4, R4.7), kept in one place so wait reasons, details and both
/// clients say the same thing.
/// </summary>
public static class RepoGroupLock
{
    /// <summary>Why a Work Item cannot be given a copy in a locked group.</summary>
    public static string LockedMessage(string groupName) => $"Repo Group {groupName} is locked.";

    /// <summary><c>Locked</c>, or <c>Locked (in use by WI-n, WI-m)</c> while Work Items still hold copies in the group.</summary>
    public static string Label(IEnumerable<int> holderNumbers)
    {
        var numbers = holderNumbers.Distinct().Order().ToList();
        return numbers.Count == 0 ? "Locked" : $"Locked (in use by {string.Join(", ", numbers.Select(n => $"WI-{n}"))})";
    }
}
