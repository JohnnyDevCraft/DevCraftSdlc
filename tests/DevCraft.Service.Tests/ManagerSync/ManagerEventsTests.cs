using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-057 (TASK-054): every Manager settings change publishes exactly one <c>manager</c> server-sent event.</summary>
[Collection("Service")]
public class ManagerEventsTests
{
    [Fact]
    public async Task PublishesOnChange()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stream = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(cancel.Token));
        await reader.ReadLineAsync(cancel.Token); // ": connected"

        (await ManagerSettingsApiTests.Put(client, """{"intervalSeconds":120}""")).EnsureSuccessStatusCode();
        Assert.False((await ManagerSettingsApiTests.Put(client, """{"intervalSeconds":1}""")).IsSuccessStatusCode);
        (await ManagerSettingsApiTests.Put(client, """{"useDefaultOrigin":false,"customOrigin":"https://manager.example.com"}""")).EnsureSuccessStatusCode();
        await client.GetStringAsync("/api/manager/status");
        await client.GetStringAsync("/api/manager/settings");
        factory.Services.GetRequiredService<EventHub>().Publish("test-sentinel");

        var managerEvents = 0;
        string? line;
        while ((line = await reader.ReadLineAsync(cancel.Token)) is not null && !line.Contains("\"test-sentinel\""))
        {
            if (line.Contains("\"kind\":\"manager\""))
            {
                managerEvents++;
            }
        }

        Assert.NotNull(line);
        Assert.Equal(2, managerEvents);
    }
}
