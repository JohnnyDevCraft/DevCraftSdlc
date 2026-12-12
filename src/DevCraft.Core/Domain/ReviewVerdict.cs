namespace DevCraft.Core.Domain;

/// <summary>A reviewer's structured answer for one commit (WI-145 R6). No verdict is never an approval.</summary>
public enum ReviewVerdict
{
    /// <summary>The change may merge; findings that do not block are in the comment.</summary>
    Approved,

    /// <summary>The change must not merge as it is.</summary>
    Blocking,
}
