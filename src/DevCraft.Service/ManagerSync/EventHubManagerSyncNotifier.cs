using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Service.Endpoints;

namespace DevCraft.Service.ManagerSync;

/// <summary>Publishes the <see cref="ManagerEndpoints.EventKind"/> server-sent event on every Manager connection change (TASK-054).</summary>
public sealed class EventHubManagerSyncNotifier(EventHub events) : IManagerSyncNotifier
{
    /// <summary>
    /// The server-sent event published when sync is pointed at, or connects to, an origin other than the default one
    /// (security review finding 2). Its <c>id</c> is the origin. Clients show it prominently.
    /// </summary>
    public const string CustomOriginEventKind = "manager-custom-origin";

    /// <summary>
    /// The server-sent event published when remote directives are turned on locally (PR #8 security review 2, finding 1).
    /// Clients show it prominently.
    /// </summary>
    public const string DirectivesEnabledEventKind = "manager-directives-enabled";

    public void Changed() => events.Publish(ManagerEndpoints.EventKind);

    public void CustomOriginInUse(string origin) => events.Publish(CustomOriginEventKind, origin);

    public void DirectivesEnabled() => events.Publish(DirectivesEnabledEventKind);
}
