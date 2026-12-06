using System.Net;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DevCraft.Service.Tests;

/// <summary>
/// Stopping the service stops the agent sessions it owns first (Spec R6.1, TASK-062, TASK-063). Each test stops its
/// own service instance, so none share the class fixture.
/// </summary>
[Collection("Service")]
public class ServiceStopApiTests
{
    private static WorkItem Item(DevCraftDbContext db) =>
        new() { Name = "Item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1 };

    private static Guid SeedOpenRun(ServiceFactory factory) => factory.WithDb(db =>
    {
        var project = new Project { Name = "Api" };
        var feature = new Feature { Name = "Login", Project = project, WorkItem = Item(db), Status = FeatureStatus.Discovery, IsActive = true };
        var run = new AgentRun
        {
            Kind = AgentRunKind.StepAgent, Feature = feature, Status = FeatureStatus.Discovery, StartedAt = DateTime.UtcNow,
            Interactive = true, ProcessId = 4242, ProcessStartedAt = DateTime.UtcNow, SessionId = 4242, TerminalId = "gnome-terminal",
        };
        db.AddRange(project, feature, run);
        db.SaveChanges();
        return run.Id;
    });

    [Fact]
    public void ApplicationStopping_StopsOwnedSessions_AndReleasesTheirRuns()
    {
        using var factory = new ServiceFactory();
        factory.CreateClient().Dispose();
        var runId = SeedOpenRun(factory);

        var options = factory.Services.GetRequiredService<AutomationOptions>();

        factory.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        Assert.True(options.Stopping);
        Assert.Contains(("RequestStop", runId), factory.Launcher.Calls);
        Assert.Contains(("CloseWindow", runId), factory.Launcher.Calls);
        // The host is gone now; read the database file it left behind.
        var builder = new DbContextOptionsBuilder<DevCraftDbContext>();
        DatabaseInitializer.Configure(builder, new DevCraft.Core.Configuration.AppConfig(), factory.DataFolder);
        using var db = new DevCraftDbContext(builder.Options);
        var run = db.AgentRuns.Single(r => r.Id == runId);
        Assert.Equal(AgentRunOutcome.Released, run.Outcome);
        Assert.Equal(AgentRunEndReason.ServiceStop, run.EndReason);
    }

    [Fact]
    public async Task PostServiceStop_RequiresTheToken_Returns202_ThenStops()
    {
        using var factory = new ServiceFactory();
        var lifetime = factory.Services.GetRequiredService<IHostApplicationLifetime>();
        var stopping = new TaskCompletionSource();
        lifetime.ApplicationStopping.Register(() => stopping.TrySetResult());

        var anonymous = await factory.CreateClient().PostAsync("/api/service/stop", null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.False(lifetime.ApplicationStopping.IsCancellationRequested);

        var response = await factory.Authorized().PostAsync("/api/service/stop", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await stopping.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task WhileStopping_OperatorRunIsRefused()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var featureId = factory.WithDb(db =>
        {
            var feature = new Feature { Name = "Idle", Project = new Project { Name = "Web" }, WorkItem = Item(db), Status = FeatureStatus.Research };
            db.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });
        factory.Services.GetRequiredService<AutomationOptions>().Stopping = true;

        var response = await client.PostAsync($"/api/features/{featureId}/run", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("service is stopping", await response.Content.ReadAsStringAsync());
        Assert.False(factory.WithDb(db => db.Features.Single(f => f.Id == featureId).RunRequested));
    }
}
