using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Data;

/// <summary>
/// What schema version 16 (WI-151) adds: the per-Project "Sync without a remote" switch, typed and bounded holds and the
/// exclusion flag on sync records, the last cycle's outcome, and the memory of removed Work Item and Project links. Every
/// default keeps the old behaviour: switch off, nothing excluded, no attempts.
/// </summary>
internal static class SchemaV16
{
    /// <summary>Each column and the SQL that adds it for a provider (<c>provider, table, column</c>).</summary>
    public static readonly (string Table, string Name, Func<string, string, string, string> Add)[] Columns =
    [
        ("Projects", "SyncWithoutRemote", SchemaUpgrader.AddBoolColumn),
        ("ManagerSyncRecords", "Excluded", SchemaUpgrader.AddBoolColumn),
        ("ManagerSyncRecords", "ExcludedBy", SchemaUpgrader.AddGuidColumn),
        ("ManagerSyncRecords", "HoldKind", (provider, table, column) => SchemaUpgrader.AddShortTextColumnNotNull(provider, table, column, "None")),
        ("ManagerSyncRecords", "HeldParentType", SchemaUpgrader.AddShortTextColumn),
        ("ManagerSyncRecords", "HeldParentSourceId", SchemaUpgrader.AddGuidColumn),
        ("ManagerSyncRecords", "HoldAttempts", SchemaUpgrader.AddIntColumnNotNull),
        ("ManagerSyncRecords", "NextAttemptAt", SchemaUpgrader.AddDateColumn),
        ("ManagerSyncStates", "LastCycleOutcome", (provider, table, column) => SchemaUpgrader.AddShortTextColumnNotNull(provider, table, column, "None")),
        ("ManagerSyncStates", "LastCycleAt", SchemaUpgrader.AddDateColumn),
        ("ManagerSyncStates", "LastCycleReason", SchemaUpgrader.AddColumn),
    ];

    /// <summary>New tables, created from the EF model with their indexes.</summary>
    public static readonly string[] Tables = ["RemovedWorkItemProjectLinks"];

    /// <summary>
    /// Classifies the holds that exist before the upgrade, once, from their reason text (TASK-043). After this the hold kind
    /// is data; the text is only shown.
    /// </summary>
    public static void ClassifyHolds(DevCraftDbContext context)
    {
        foreach (var record in context.ManagerSyncRecords.Where(r => r.HeldReason != null).ToList())
        {
            record.HoldKind = Classify(record.HeldReason!);
        }

        context.SaveChanges();
    }

    internal static ManagerHoldKind Classify(string reason) => reason switch
    {
        ManagerSyncValidator.LocalOnlyNeedsUpgrade => ManagerHoldKind.NeedsManagerUpgrade,
        _ when ManagerSyncValidator.IsValidatorReason(reason) => ManagerHoldKind.Validator,
        ManagerSyncHoldReasons.ServerError => ManagerHoldKind.ServerError,
        _ when reason.Contains("(HTTP 413)", StringComparison.Ordinal) => ManagerHoldKind.TooLarge,
        _ => ManagerHoldKind.Rejected,
    };
}
