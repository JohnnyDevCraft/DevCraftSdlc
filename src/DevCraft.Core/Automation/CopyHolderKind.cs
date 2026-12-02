namespace DevCraft.Core.Automation;

/// <summary>How a Work Item holds a working copy.</summary>
public enum CopyHolderKind
{
    /// <summary>An open Feature is assigned to the copy and writes to it.</summary>
    Writes,

    /// <summary>A Work Item reads the Project (Reference Only) and has open Features in the copy's group.</summary>
    ReadOnly,

    /// <summary>An open review run works in the copy. Shown and respected by Reset, but not an allocation hold (D16).</summary>
    Review,
}
