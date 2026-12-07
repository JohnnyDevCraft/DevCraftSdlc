using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Counts <c>manager</c> event announcements.</summary>
internal sealed class CountingManagerSyncNotifier : IManagerSyncNotifier
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Changed() => Interlocked.Increment(ref _count);

    public void CustomOriginInUse(string origin)
    {
    }

    public void DirectivesEnabled()
    {
    }
}
