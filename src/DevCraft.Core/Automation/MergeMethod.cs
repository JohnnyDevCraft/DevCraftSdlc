namespace DevCraft.Core.Automation;

/// <summary>How DevCraft asks GitHub to merge (WI-145 R24); the queue decides its own method.</summary>
public enum MergeMethod
{
    Merge,
    Squash,
    Rebase,
    Queue,
}
