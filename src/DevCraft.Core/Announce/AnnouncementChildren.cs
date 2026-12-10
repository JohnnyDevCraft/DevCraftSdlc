namespace DevCraft.Core.Announce;

/// <summary>How a Work Item's Features stand, for the roll-up wording (WI-140 R5.8).</summary>
public sealed record AnnouncementChildren(int Complete, int Canceled, int Open);
