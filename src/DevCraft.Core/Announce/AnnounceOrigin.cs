namespace DevCraft.Core.Announce;

/// <summary>Who caused a committed change (WI-140 R5.2). Silent changes are history and are never spoken.</summary>
public enum AnnounceOrigin
{
    Automation,
    AgentReport,
    Operator,
    Tracker,
    Manager,
    Rollup,
    Silent,
}
