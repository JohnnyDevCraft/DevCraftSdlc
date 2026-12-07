using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Reads the eight synced tables and projects each row to its DTO and hash (R17). The full scan, the single-record scan
/// (A10) and the batch builder all use this one path, so a record hashes the same however it is read.
/// </summary>
public sealed class ManagerSyncReader(ManagerSyncMapper mapper)
{
    /// <summary>Every synced record, types in dependency order.</summary>
    public async Task<List<ManagerSyncItem>> ReadAllAsync(DevCraftDbContext db, CancellationToken cancellationToken = default)
    {
        var items = new List<ManagerSyncItem>();
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            items.AddRange(await ReadAsync(db, type, id: null, cancellationToken));
        }

        return items;
    }

    /// <summary>One record, or null when it no longer exists.</summary>
    public async Task<ManagerSyncItem?> ReadOneAsync(DevCraftDbContext db, ManagerSyncEntityType type, Guid id, CancellationToken cancellationToken = default) =>
        (await ReadAsync(db, type, id, cancellationToken)).SingleOrDefault();

    private Task<List<ManagerSyncItem>> ReadAsync(DevCraftDbContext db, ManagerSyncEntityType type, Guid? id, CancellationToken cancellationToken) => type switch
    {
        ManagerSyncEntityType.Projects => Read(Filter(db.Projects, id), type, p => p.Id, mapper.Map, _ => [], cancellationToken),
        ManagerSyncEntityType.RepoGroups => Read(Filter(db.RepoGroups, id), type, g => g.Id, mapper.Map, _ => [], cancellationToken),
        ManagerSyncEntityType.Repos => Read(
            Filter(db.Repos, id),
            type,
            r => r.Id,
            mapper.Map,
            r => Parents((ManagerSyncEntityType.Projects, r.ProjectId), (ManagerSyncEntityType.RepoGroups, r.RepoGroupId)),
            cancellationToken),
        ManagerSyncEntityType.WorkItems => Read(WorkItems(db, id), type, w => w.Id, mapper.Map, _ => [], cancellationToken),
        ManagerSyncEntityType.WorkItemProjects => Read(
            Filter(db.WorkItemProjects, id),
            type,
            l => l.Id,
            mapper.Map,
            l => Parents((ManagerSyncEntityType.WorkItems, l.WorkItemId), (ManagerSyncEntityType.Projects, l.ProjectId)),
            cancellationToken),
        ManagerSyncEntityType.Features => Read(
            Filter(db.Features, id),
            type,
            f => f.Id,
            mapper.Map,
            f => Parents((ManagerSyncEntityType.Projects, f.ProjectId), (ManagerSyncEntityType.WorkItems, f.WorkItemId), (ManagerSyncEntityType.Repos, f.RepoId)),
            cancellationToken),
        ManagerSyncEntityType.FeatureDocs => Read(
            Filter(db.FeatureDocs, id),
            type,
            d => d.Id,
            mapper.Map,
            d => Parents((ManagerSyncEntityType.Features, d.FeatureId)),
            cancellationToken),
        ManagerSyncEntityType.FeatureLogs => Read(
            Filter(db.FeatureLogs, id),
            type,
            l => l.Id,
            mapper.Map,
            l => Parents((ManagerSyncEntityType.Features, l.FeatureId)),
            cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    private static async Task<List<ManagerSyncItem>> Read<T>(
        IQueryable<T> query,
        ManagerSyncEntityType type,
        Func<T, Guid> idOf,
        Func<T, object> map,
        Func<T, IReadOnlyList<ManagerSyncRef>> parentsOf,
        CancellationToken cancellationToken)
        where T : class
    {
        var rows = await query.AsNoTracking().ToListAsync(cancellationToken);
        var items = new List<ManagerSyncItem>(rows.Count);
        foreach (var row in rows)
        {
            var dto = map(row);
            items.Add(new ManagerSyncItem(new ManagerSyncRef(type, idOf(row)), dto, ManagerSyncCanonicalJson.Hash(dto), parentsOf(row)));
        }

        return items;
    }

    private static IQueryable<T> Filter<T>(DbSet<T> set, Guid? id)
        where T : class =>
        id is { } value ? set.Where(e => EF.Property<Guid>(e, "Id") == value) : set;

    /// <summary>Work items without the dossier and init plan, which are never sent and can be large.</summary>
    private static IQueryable<WorkItem> WorkItems(DevCraftDbContext db, Guid? id) =>
        Filter(db.WorkItems, id).Select(w => new WorkItem
        {
            Id = w.Id,
            Number = w.Number,
            Name = w.Name,
            Description = w.Description,
            RepoSteps = w.RepoSteps,
            AcceptanceCriteria = w.AcceptanceCriteria,
            System = w.System,
            ExternalId = w.ExternalId,
            ExternalUrl = w.ExternalUrl,
            DateCreated = w.DateCreated,
            Status = w.Status,
            DateCompleted = w.DateCompleted,
            AutomationLevel = w.AutomationLevel,
            LastError = w.LastError,
            LastErrorAt = w.LastErrorAt,
            LastErrorDismissedAt = w.LastErrorDismissedAt,
        });

    private static IReadOnlyList<ManagerSyncRef> Parents(params (ManagerSyncEntityType Type, Guid? Id)[] parents) =>
        [.. parents.Where(p => p.Id is not null).Select(p => new ManagerSyncRef(p.Type, p.Id!.Value))];
}
