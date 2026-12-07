using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Display names for held records in Manager status (R22): the name the operator knows the record by, following the
/// fields the outbox uses for held reasons (name, folder name, file name, type). A work item link shows its work item's
/// name; a Feature log shows its type and date. A record that no longer exists has no name.
/// </summary>
public static class ManagerHeldRecordNames
{
    public static async Task<Dictionary<Guid, string?>> ReadAsync(
        DevCraftDbContext db,
        ManagerSyncEntityType type,
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var names = type switch
        {
            ManagerSyncEntityType.Projects => await db.Projects.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, Name = (string?)p.Name }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.RepoGroups => await db.RepoGroups.Where(g => ids.Contains(g.Id)).Select(g => new { g.Id, Name = (string?)g.Name }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.Repos => await db.Repos.Where(r => ids.Contains(r.Id)).Select(r => new { r.Id, Name = (string?)r.FolderName }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.WorkItems => await db.WorkItems.Where(w => ids.Contains(w.Id)).Select(w => new { w.Id, Name = (string?)w.Name }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.WorkItemProjects => await db.WorkItemProjects.Where(l => ids.Contains(l.Id)).Select(l => new { l.Id, Name = (string?)l.WorkItem.Name }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.Features => await db.Features.Where(f => ids.Contains(f.Id)).Select(f => new { f.Id, Name = (string?)f.Name }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.FeatureDocs => (await db.FeatureDocs.Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, d.FileName, d.Type }).ToListAsync(cancellationToken))
                .Select(d => new { d.Id, Name = (string?)(string.IsNullOrWhiteSpace(d.FileName) ? d.Type.ToString() : d.FileName) }).ToList(),
            ManagerSyncEntityType.FeatureLogs => (await db.FeatureLogs.Where(l => ids.Contains(l.Id)).Select(l => new { l.Id, l.Type, l.LogDate }).ToListAsync(cancellationToken))
                .Select(l => new { l.Id, Name = (string?)LogName(l.Type, l.LogDate) }).ToList(),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };

        return names.ToDictionary(n => n.Id, n => string.IsNullOrWhiteSpace(n.Name) ? null : n.Name);
    }

    /// <summary>A log's type and UTC date, so held logs can be told apart without showing their content (review 2, N4).</summary>
    private static string LogName(Domain.LogType type, DateTime? logDate) => logDate is { } date
        ? $"{type} {DateTime.SpecifyKind(date, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)} UTC"
        : type.ToString();
}
