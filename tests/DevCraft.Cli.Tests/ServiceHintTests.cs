using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Tests;

public class ServiceHintTests
{
    private sealed class FakeManager(ServiceState state, bool throws = false) : IServiceManager
    {
        public ServiceResult Install() => ServiceResult.Success;
        public ServiceResult Uninstall() => ServiceResult.Success;
        public ServiceResult Start() => ServiceResult.Success;
        public ServiceResult Stop() => ServiceResult.Success;
        public ServiceStatus Status() => throws ? throw new InvalidOperationException("no launchctl") : new ServiceStatus(state);
    }

    [Fact]
    public void InstalledButStopped_PrintsHint()
    {
        Assert.Equal("DevCraft service is stopped; run `devcraft service start` to import library updates.", ServiceHint.For(new FakeManager(ServiceState.Stopped)));
    }

    [Fact]
    public void Running_NoHint() => Assert.Null(ServiceHint.For(new FakeManager(ServiceState.Running)));

    [Fact]
    public void NotInstalled_NoHint() => Assert.Null(ServiceHint.For(new FakeManager(ServiceState.NotInstalled)));

    [Fact]
    public void StatusFails_NoHint() => Assert.Null(ServiceHint.For(new FakeManager(ServiceState.Stopped, throws: true)));
}
