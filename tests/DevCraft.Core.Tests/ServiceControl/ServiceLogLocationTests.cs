using System.Runtime.InteropServices;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>Where the operator looks when the service did not start (WI-160 TEST-065).</summary>
public sealed class ServiceLogLocationTests
{
    [Fact]
    public void Mac_IsTheServiceLog() =>
        Assert.Equal("/d/logs/service.log", ServiceLogLocation.Describe("/d", OSPlatform.OSX));

    [Fact]
    public void Linux_AlsoNamesTheJournal() =>
        Assert.Equal("/d/logs, or run: journalctl --user -u devcraft.service", ServiceLogLocation.Describe("/d", OSPlatform.Linux));

    [Fact]
    public void Windows_IsTheLogsFolder() =>
        Assert.Equal(@"C:\d\logs", ServiceLogLocation.Describe(@"C:\d", OSPlatform.Windows));
}
