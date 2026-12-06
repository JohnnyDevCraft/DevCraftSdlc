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
}
