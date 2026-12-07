using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Service.ManagerSync;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// Security review finding 2: any holder of the local API token (every agent run has it) can point sync at another
/// server. Until an operator-only proof exists, a non-default origin is always visible: the status says so, and switching
/// to one or connecting to one raises the <see cref="EventHubManagerSyncNotifier.CustomOriginEventKind"/> event.
/// </summary>
[Collection("Service")]
public class ManagerCustomOriginTests
{
    private const string CustomOrigin = "https://manager.example.com";

    [Fact]
    public async Task StatusReportsTheDefaultOriginAsNotCustom()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");

        Assert.False(status!["isCustomOrigin"]!.GetValue<bool>());
    }

    [Fact]
    public async Task StatusReportsACustomOrigin()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        (await ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{CustomOrigin}}"}""")).EnsureSuccessStatusCode();

        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");

        Assert.True(status!["isCustomOrigin"]!.GetValue<bool>());
    }

    [Fact]
    public async Task SwitchingToACustomOriginRaisesTheEvent()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var events = await CustomOriginEventsAsync(factory, client, () =>
            ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{CustomOrigin}}"}"""));

        Assert.Contains(events, line => line.Contains($"\"id\":\"{CustomOrigin}\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConnectingToACustomOriginRaisesTheEvent()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        (await ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{CustomOrigin}}"}""")).EnsureSuccessStatusCode();

        var events = await CustomOriginEventsAsync(factory, client, () => client.PostAsync("/api/manager/connect", null));

        Assert.Single(events);
    }

    [Fact]
    public async Task TheDefaultOriginRaisesNoEvent()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();

        var events = await CustomOriginEventsAsync(factory, client, () => client.PostAsync("/api/manager/connect", null));

        Assert.Empty(events);
    }

    /// <summary>The custom-origin event lines published while <paramref name="action"/> runs.</summary>
    private static async Task<List<string>> CustomOriginEventsAsync(ServiceFactory factory, HttpClient client, Func<Task<HttpResponseMessage>> action)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stream = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(cancel.Token));
        await reader.ReadLineAsync(cancel.Token); // ": connected"

        await action();
        factory.Services.GetRequiredService<EventHub>().Publish("test-sentinel");

        var found = new List<string>();
        string? line;
        while ((line = await reader.ReadLineAsync(cancel.Token)) is not null && !line.Contains("\"test-sentinel\""))
        {
            if (line.Contains($"\"kind\":\"{EventHubManagerSyncNotifier.CustomOriginEventKind}\"", StringComparison.Ordinal))
            {
                found.Add(line);
            }
        }

        return found;
    }
}
