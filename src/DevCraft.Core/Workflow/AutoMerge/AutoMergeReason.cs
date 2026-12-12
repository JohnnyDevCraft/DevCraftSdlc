using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// One thing that decides a Feature's automatic merge (WI-145 R7): the status it stands for, a stable code and the text both
/// clients show unchanged. <paramref name="NeedsPerson"/> is true when nothing DevCraft does will clear it.
/// </summary>
public sealed record AutoMergeReason(AutoMergeStatus Status, string Code, string Text, bool NeedsPerson = false);
