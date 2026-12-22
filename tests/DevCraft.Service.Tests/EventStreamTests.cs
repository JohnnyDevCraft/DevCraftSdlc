using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DevCraft.Service.Tests;

/// <summary>An open event stream never holds the service stop (WI-160 R14).</summary>
[Collection("Service")]
public sealed class EventStreamTests
{
    [Fact]
    public async Task Stream_Ends_WhenApplicationStops()
    {
        using var factory = new ServiceFactory();
        using var client = factory.Authorized();
        using var response = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[256];
        Assert.True(await stream.ReadAsync(buffer) > 0);
        var hub = factory.Services.GetRequiredService<EventHub>();
        Assert.Equal(1, hub.SubscriberCount);

        _ = Task.Run(() => factory.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication());

        while (await stream.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(10)) > 0)
        {
        }

        Assert.Equal(0, hub.SubscriberCount);
    }
}
