using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Service.Tests;

[Collection("Service")]
public class TerminalsApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public TerminalsApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task Get_ReturnsDiscoveredAndSelected()
    {
        var body = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/terminals");

        var expectedPlatform = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "MacOS" : "Linux";
        Assert.Equal(expectedPlatform, body!["platform"]!.GetValue<string>());
        Assert.Equal("", body["selected"]!.GetValue<string>());
        var terminals = body["terminals"]!.AsArray();
        Assert.NotEmpty(terminals);
        Assert.All(terminals, t =>
        {
            Assert.False(string.IsNullOrEmpty(t!["id"]!.GetValue<string>()));
            Assert.False(string.IsNullOrEmpty(t["name"]!.GetValue<string>()));
            _ = t["available"]!.GetValue<bool>();
        });
        Assert.DoesNotContain(terminals, t => t!["id"]!.GetValue<string>() == "warp");
    }
}
