using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.LocalOnly;

/// <summary>Helpers for the local-only exclusion tests (WI-151 Phase 7).</summary>
internal static class LocalOnlyScenario
{
    /// <summary>Every ID and text of <paramref name="tree"/> that must never leave the machine.</summary>
    public static IEnumerable<Guid> Ids(ProjectTree tree) =>
        [tree.Project.Id, tree.Repo.Id, tree.Link.Id, tree.Feature.Id, tree.Doc.Id, tree.Log.Id, tree.WorkItem.Id];

    /// <summary>Every record any batch carried, live or tombstone.</summary>
    public static List<ManagerSyncWireRecord> Sent(ManagerSyncTestEngine engine, int from = 0) =>
        [.. engine.Api.Batches.Skip(from).SelectMany(b => b.Batch.Records)];

    public static void SetCapabilities(ManagerSyncDb db, params string[] capabilities) => db.Write(context =>
    {
        var state = context.ManagerSyncStates.SingleOrDefault();
        if (state is null)
        {
            state = new ManagerSyncState();
            context.ManagerSyncStates.Add(state);
        }

        state.Capabilities = ManagerSyncCapabilities.Serialize(capabilities);
    });

    public static void OptIn(ManagerSyncDb db, Guid projectId, bool on = true) =>
        db.Write(context => context.Projects.Single(p => p.Id == projectId).SyncWithoutRemote = on);

    public static void SetRemote(ManagerSyncDb db, Guid projectId, string remote) =>
        db.Write(context => context.Projects.Single(p => p.Id == projectId).RemoteRepoUrl = remote);

    public static Project Project(ManagerSyncDb db, Guid id) => db.CreateDbContext().Projects.Single(p => p.Id == id);
}
