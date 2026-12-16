namespace DevCraft.Core.ManagerSync;

/// <summary>What the connected Manager accepts, for the pre-send checks (WI-151 TASK-081).</summary>
public sealed record ManagerSyncPolicy(IReadOnlyList<string> Capabilities)
{
    /// <summary>No capabilities: an older Manager, or none connected yet.</summary>
    public static readonly ManagerSyncPolicy None = new([]);

    public bool AcceptsLocalOnlyProjects => ManagerSyncCapabilities.Has(Capabilities, ManagerSyncCapabilities.LocalOnlyProjects);
}
