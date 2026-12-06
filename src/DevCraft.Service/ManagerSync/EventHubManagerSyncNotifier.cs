using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Service.Endpoints;

namespace DevCraft.Service.ManagerSync;

/// <summary>Publishes the <see cref="ManagerEndpoints.EventKind"/> server-sent event on every Manager connection change (TASK-054).</summary>
public sealed class EventHubManagerSyncNotifier(EventHub events) : IManagerSyncNotifier
{
    public void Changed() => events.Publish(ManagerEndpoints.EventKind);
}
