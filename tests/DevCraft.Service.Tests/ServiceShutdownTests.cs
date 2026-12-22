using System.Diagnostics;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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

    /// <summary>
    /// How the stop callback (the agent cleanup) and the host timeout combine, with a request that ends on
    /// <c>ApplicationStopping</c> still open (WI-160 TEST-004): the callback always runs to its end, and the stop takes no
    /// longer than the callback needs, whichever limit is the larger one.
    /// </summary>
    [Theory]
    [InlineData(3, 1)]
    [InlineData(1, 6)]
    public async Task SlowStopCallback_RunsToItsEnd_AndTotalIsTheLongerLimit(int callbackSeconds, int hostTimeoutSeconds)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(hostTimeoutSeconds));
        await using var app = builder.Build();
        var opened = new TaskCompletionSource();
        app.MapGet("/open", async (HttpContext context, IHostApplicationLifetime lifetime) =>
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
            opened.SetResult();
            await Task.Delay(Timeout.Infinite, linked.Token).ContinueWith(_ => { }, TaskScheduler.Default);
        });
        var finished = false;
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(callbackSeconds));
            finished = true;
        });
        await app.StartAsync();
        using var client = new HttpClient();
        var request = client.GetAsync(app.Urls.First() + "/open");
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var watch = Stopwatch.StartNew();
        var stopped = app.WaitForShutdownAsync();
        _ = Task.Run(app.Lifetime.StopApplication);
        await stopped;

        Assert.True(finished);
        Assert.InRange(watch.Elapsed.TotalSeconds, callbackSeconds - 0.1, callbackSeconds + 2.5);
        await request.ContinueWith(_ => { }, TaskScheduler.Default);
    }
}
