namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>Tells the clients that the Manager connection state changed (the service publishes the <c>manager</c> event).</summary>
public interface IManagerSyncNotifier
{
    void Changed();
}
