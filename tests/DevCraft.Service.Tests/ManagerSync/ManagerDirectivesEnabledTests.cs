using DevCraft.Service.ManagerSync;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// PR #8 security review 2, finding 1: every agent run holds the local API token, so it could turn remote directives on
/// without the operator seeing it. Turning them on (off to on) is therefore logged as a warning and raises the
/// <see cref="EventHubManagerSyncNotifier.DirectivesEnabledEventKind"/> event, which the UI and CLI show as a banner.
/// </summary>
[Collection("Service")]
public class ManagerDirectivesEnabledTests
{
    [Fact]
    public async Task TurningDirectivesOnIsLoggedAndAnnounced()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var events = await EventsAsync(factory, client, () => ManagerSettingsApiTests.Put(client, """{"directivesEnabled":true}"""));

        Assert.Single(events);
        var logs = Path.Combine(factory.DataFolder, "logs");
        var text = string.Concat(Directory.GetFiles(logs, "service-*.jsonl").Select(File.ReadAllText));
        Assert.Contains("directives-enabled", text);
        Assert.Contains("Remote directives were turned on", text);
    }

    [Fact]
    public async Task SavingWithoutTurningThemOnRaisesNoEvent()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        (await ManagerSettingsApiTests.Put(client, """{"directivesEnabled":true}""")).EnsureSuccessStatusCode();

        var already = await EventsAsync(factory, client, () => ManagerSettingsApiTests.Put(client, """{"directivesEnabled":true,"intervalSeconds":120}"""));
        var off = await EventsAsync(factory, client, () => ManagerSettingsApiTests.Put(client, """{"directivesEnabled":false}"""));

        Assert.Empty(already);
        Assert.Empty(off);
    }

    private static async Task<List<string>> EventsAsync(ServiceFactory factory, HttpClient client, Func<Task<HttpResponseMessage>> action)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stream = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(cancel.Token));
        await reader.ReadLineAsync(cancel.Token); // ": connected"

        (await action()).EnsureSuccessStatusCode();
        factory.Services.GetRequiredService<EventHub>().Publish("test-sentinel");

        var found = new List<string>();
        string? line;
        while ((line = await reader.ReadLineAsync(cancel.Token)) is not null && !line.Contains("\"test-sentinel\""))
        {
            if (line.Contains($"\"kind\":\"{EventHubManagerSyncNotifier.DirectivesEnabledEventKind}\"", StringComparison.Ordinal))
            {
                found.Add(line);
            }
        }

        return found;
    }
}
