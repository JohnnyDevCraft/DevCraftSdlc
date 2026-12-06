using System.Net;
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
            Assert.Contains(t["close"]!.GetValue<string>(), new[] { "OnExit", "ByHandle", "Limited" });
        });
        Assert.DoesNotContain(terminals, t => t!["id"]!.GetValue<string>() == "warp");
    }

    [Fact]
    public async Task PutSettings_NewUndetectedTerminal_Returns400_AndSavesNothing()
    {
        var client = _factory.Authorized();
        var settings = (await client.GetFromJsonAsync<JsonObject>("/api/settings"))!;
        settings["terminal"]!["default"] = "no-such-terminal";
        settings["automation"]!["loopIntervalSeconds"] = 77;

        var response = await client.PutAsJsonAsync("/api/settings", settings);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>();
        Assert.Contains("'no-such-terminal'", error);
        var saved = (await client.GetFromJsonAsync<JsonObject>("/api/settings"))!;
        Assert.NotEqual(77, saved["automation"]!["loopIntervalSeconds"]!.GetValue<int>());
        Assert.True(saved["terminal"]!["default"] is null || saved["terminal"]!["default"]!.GetValue<string>() == "");
    }

    [Fact]
    public async Task PutSettings_EmptyTerminal_IsAccepted()
    {
        var client = _factory.Authorized();
        var settings = (await client.GetFromJsonAsync<JsonObject>("/api/settings"))!;
        settings["terminal"]!["default"] = "";

        var response = await client.PutAsJsonAsync("/api/settings", settings);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
