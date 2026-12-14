using System.Text.Json;

namespace DevCraft.Core.ManagerSync;

/// <summary>Capability names from Manager's discovery document, stored in the state row as a JSON array (D4, D12-B).</summary>
public static class ManagerSyncCapabilities
{
    /// <summary>Manager deletes nothing present on a Full or Reconciliation session (WI-129 problem 1 fixed, R25).</summary>
    public const string SafeFullSync = "safe-full-sync";

    /// <summary>Manager pages what it holds per entity type at <c>GET /api/v1/sync/inventory</c> (WI-151 R11, R12).</summary>
    public const string SyncInventory = "sync-inventory";

    /// <summary>Manager accepts a Project with <c>local_only: true</c> and no remote (WI-151 R18).</summary>
    public const string LocalOnlyProjects = "local-only-projects";

    /// <summary>The stored JSON array of capability names; anything unreadable reads as none.</summary>
    public static IReadOnlyList<string> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string?>>(json)?.OfType<string>().ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<string> capabilities) => JsonSerializer.Serialize(capabilities.ToList());

    public static bool Has(IEnumerable<string> capabilities, string capability) => capabilities.Contains(capability, StringComparer.Ordinal);

    public static bool HasSafeFullSync(IEnumerable<string> capabilities) => capabilities.Contains(SafeFullSync, StringComparer.Ordinal);
}
