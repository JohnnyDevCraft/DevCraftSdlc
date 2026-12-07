namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>Tells the clients that the Manager connection state changed (the service publishes the <c>manager</c> event).</summary>
public interface IManagerSyncNotifier
{
    void Changed();

    /// <summary>
    /// Sync was pointed at, or is connecting to, <paramref name="origin"/>, which is not the default DevCraft Manager.
    /// Clients show this prominently, because anyone holding the local API token can make that change (security review
    /// finding 2).
    /// </summary>
    void CustomOriginInUse(string origin);

    /// <summary>
    /// Remote directives were just turned on locally (off to on). Clients show this prominently, because anyone holding
    /// the local API token can make that change (PR #8 security review 2, finding 1).
    /// </summary>
    void DirectivesEnabled();
}
