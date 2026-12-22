using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Service.Tests.Processes;

/// <summary>
/// A normal stop ends well inside launchd's 60 seconds while clients hold requests open (WI-160 R14). Only Kestrel in a
/// real process shows the wait: the in-memory test server does not keep the host alive for an open request.
/// </summary>
[Collection(ServiceProcessCollection.Name)]
public sealed class ServiceStopProcessTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>Keeps a failing run short: the defect made the stop take 55 seconds.</summary>
    private static readonly TimeSpan GiveUp = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task Stop_WithEventsClient_ExitsWithin10Seconds()
    {
        using var service = new ServiceProcess();
        await service.StartHealthyAsync();
        using var client = service.Client();
        using var response = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        Assert.True(await stream.ReadAsync(new byte[64]) > 0);

        await service.RequestStopAsync();
        var took = await service.WaitForExitAsync(GiveUp);

        Assert.True(took < Limit, $"The stop took {took?.ToString() ?? "more than " + GiveUp}.");
        Assert.Equal(0, service.ExitCode);
    }

    [Fact]
    public async Task Stop_WithValidationWaitOpen_ExitsWithin10Seconds()
    {
        using var service = new ServiceProcess();
        var run = new AgentRun
        {
            Kind = AgentRunKind.BuildTest, StartedAt = DateTime.UtcNow,
            Payload = new ValidationPayload("b", "h", "main", "c", "t", service.Root, service.Root, "h").ToJson(),
        };
        service.WithDb(db =>
        {
            db.AgentRuns.Add(run);
            db.SaveChanges();
        });
        await service.StartHealthyAsync();
        using var client = service.Client();
        var commands = $"/api/runs/{run.Id}/validation/commands";
        var started = await client.PostAsJsonAsync(commands, new { kind = "build", command = OperatingSystem.IsWindows() ? "Start-Sleep 45" : "sleep 45" });
        Assert.True(started.IsSuccessStatusCode, await started.Content.ReadAsStringAsync());
        var command = (await started.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<Guid>();
        var waiting = client.GetAsync($"{commands}/{command}?wait=60");
        await Task.Delay(1000);
        Assert.False(waiting.IsCompleted);

        await service.RequestStopAsync();
        var took = await service.WaitForExitAsync(GiveUp);

        Assert.True(took < Limit, $"The stop took {took?.ToString() ?? "more than " + GiveUp}.");
        Assert.Equal(0, service.ExitCode);
        Assert.DoesNotContain("Exception", service.Error);
        // The command may outlive the service; it must not hold the port (WI-160 R18: sockets are not inherited on Windows).
        service.AssertPortFree();
    }
}
