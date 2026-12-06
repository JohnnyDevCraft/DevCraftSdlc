using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Service.Tests;

/// <summary>
/// The service stop is one deadline (Spec R6.1, code review #1): the lock wait and the stop grace together always leave
/// time to force every session and close its window before the host timeout.
/// </summary>
public class ServiceShutdownTests
{
    [Fact]
    public void LockWait_LeavesTheForceReserve()
    {
        Assert.Equal(ServiceShutdown.Budget - ServiceShutdown.ForceReserve, ServiceShutdown.LockWait(ServiceShutdown.Budget));
        Assert.True(ServiceShutdown.Budget + TimeSpan.FromSeconds(5) <= ServiceShutdown.HostTimeout);
    }

    [Theory]
    [InlineData(45, 10, 10)] // lock free at once: the full grace
    [InlineData(20, 10, 5)] // lock held 25 s: the grace shrinks so the force pass still fits
    [InlineData(15, 10, 0)] // lock held to the end of its wait: force at once
    [InlineData(5, 10, 0)]
    public void GraceLeft_ShrinksSoTheForcePassFitsTheDeadline(int remainingSeconds, int graceSeconds, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds),
            ServiceShutdown.GraceLeft(TimeSpan.FromSeconds(remainingSeconds), TimeSpan.FromSeconds(graceSeconds)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10, 10)]
    [InlineData(60, 30)]
    public void StopGraceSeconds_IsClampedToOneToThirty(int configured, int expected)
    {
        var config = new AppConfig();
        config.Automation.StopGraceSeconds = configured;

        var options = AutomationOptions.From(config, "/tmp/data", "token", "");

        Assert.Equal(TimeSpan.FromSeconds(expected), options.StopGrace);
        Assert.True(AutomationOptions.MaxStopGrace + ServiceShutdown.ForceReserve <= ServiceShutdown.Budget);
    }
}
