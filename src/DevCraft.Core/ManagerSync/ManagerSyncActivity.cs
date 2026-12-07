namespace DevCraft.Core.ManagerSync;

/// <summary>The counts a heartbeat reports (R16): active Features and agent runs still going.</summary>
public sealed record ManagerSyncActivity(int ActiveWork, int ActiveAgents);
