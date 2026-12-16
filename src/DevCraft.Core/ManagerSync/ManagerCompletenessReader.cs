using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// How complete the copy on Manager is, from stored values only (WI-151 TASK-103, R21): live records per entity type and per
/// Project, as acknowledged, pending, held or excluded. Excluded counts come from the eligibility rules, so records of a
/// local-only Project that were never tracked are counted too. Repo Groups and Work Items go under "no single Project".
/// </summary>
public sealed class ManagerCompletenessReader(IDbContextFactory<DevCraftDbContext> factory)
{
    public const string NoSingleProject = "No single Project";

    public async Task<ManagerCompletenessView> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var eligibility = await ManagerSyncEligibility.ReadAsync(db, cancellationToken);
        var types = new List<ManagerCompletenessRowView>();
        var projects = new Dictionary<Guid, Counts>();
        var none = new Counts();
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            var rows = await db.ManagerSyncRecords.AsNoTracking()
                .Where(r => r.EntityType == type && !r.Deleted && !r.Excluded)
                .Select(r => new { r.SourceId, Held = r.HeldReason != null, Acknowledged = r.AcknowledgedRevision != null && r.AcknowledgedRevision >= r.Revision })
                .ToListAsync(cancellationToken);
            var excluded = eligibility.Excluded.Where(e => e.EntityType == type).Select(e => e.SourceId).ToList();
            var owners = await ManagerRecordProjects.ReadAsync(db, type, [.. rows.Select(r => r.SourceId).Where(id => !eligibility.IsExcluded(new ManagerSyncRef(type, id))), .. excluded], cancellationToken);
            var total = new Counts();
            foreach (var row in rows.Where(r => !eligibility.IsExcluded(new ManagerSyncRef(type, r.SourceId))))
            {
                var state = row.Held ? State.Held : row.Acknowledged ? State.Acknowledged : State.Pending;
                total.Add(state);
                Owner(owners.GetValueOrDefault(row.SourceId)).Add(state);
            }

            foreach (var id in excluded)
            {
                total.Add(State.Excluded);
                Owner(owners.GetValueOrDefault(id)).Add(State.Excluded);
            }

            types.Add(total.Row(type, null, ManagerSyncEntityTypes.WireName(type)));
        }

        var names = await ManagerRecordProjects.NamesAsync(db, projects.Keys, cancellationToken);
        var projectRows = projects
            .Select(p => p.Value.Row(null, p.Key, names.GetValueOrDefault(p.Key)))
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.ProjectId)
            .ToList();
        if (!none.IsEmpty)
        {
            projectRows.Add(none.Row(null, null, NoSingleProject));
        }

        return new ManagerCompletenessView(types, projectRows);

        Counts Owner(Guid? project)
        {
            if (project is not { } id)
            {
                return none;
            }

            if (!projects.TryGetValue(id, out var counts))
            {
                projects[id] = counts = new Counts();
            }

            return counts;
        }
    }

    private enum State
    {
        Acknowledged,
        Pending,
        Held,
        Excluded,
    }

    private sealed class Counts
    {
        private readonly int[] _values = new int[4];

        public bool IsEmpty => _values.All(v => v == 0);

        public void Add(State state) => _values[(int)state]++;

        public ManagerCompletenessRowView Row(ManagerSyncEntityType? type, Guid? project, string? name) =>
            new(type, project, name, _values[0], _values[1], _values[2], _values[3]);
    }
}
