using System.Diagnostics;
using DevCraft.Core.Api;

namespace DevCraft.Core.Tests;

/// <summary>The health probe gives up quickly, so a hung service opens recovery instead of blocking launch for 150 s.</summary>
public sealed class HealthProbeTimeoutTests
{
    private static readonly string TokenFile = Path.Combine(Path.GetTempPath(), "devcraft-probe-missing-token");

    [Fact]
    public void ProbeTimeoutDefaultsToFiveSeconds()
    {
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, new HangingHttpHandler());

        Assert.Equal(TimeSpan.FromSeconds(5), connection.ProbeTimeout);
    }

    [Fact]
    public async Task HungServiceHealthTimesOutAtProbeTimeout()
    {
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, new HangingHttpHandler(), probeTimeout: TimeSpan.FromMilliseconds(200));
        var client = new DevCraftApiClient(connection);
        var watch = Stopwatch.StartNew();

        var health = await client.GetHealthAsync();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), watch.Elapsed.ToString());
        Assert.Equal(ApiResultKind.Unreachable, health.Kind);
        Assert.Equal(ApiFailure.Timeout, health.Failure);
    }
}
