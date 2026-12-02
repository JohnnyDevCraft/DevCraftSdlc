using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Service.Tests;

[Collection("Service")]
public class ServiceLogApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public ServiceLogApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private string LogFolder => Path.Combine(_factory.DataFolder, "logs");

    private void Seed()
    {
        Directory.CreateDirectory(LogFolder);
        File.WriteAllLines(Path.Combine(LogFolder, "service-2026-01-05.jsonl"),
        [
            """{"id":"6d7a1f43-7a37-4c5e-9a43-2b0d6f6a7d01","start":"2026-01-05T09:00:00Z","end":"2026-01-05T09:01:00Z","level":"Error","category":"Agent","action":"headless","message":"Claude Code exited with code 127.","agent":{"shell":"/bin/zsh","command":"claude -p","workingDirectory":"/w","childPath":"/usr/bin","exitCode":127,"timedOut":false,"output":"zsh: command not found: claude"}}""",
            """{"id":"6d7a1f43-7a37-4c5e-9a43-2b0d6f6a7d02","start":"2026-01-05T10:00:00Z","level":"Information","category":"Library","action":"import","message":"Imported 3 skills"}""",
        ]);
    }

    [Fact]
    public async Task Get_ServiceLogDates_ReturnsDates()
    {
        Seed();

        var dates = await _factory.Authorized().GetFromJsonAsync<string[]>("/api/service-log/dates");

        Assert.Contains("2026-01-05", dates!);
    }

    [Fact]
    public async Task Get_ServiceLog_ReturnsFilteredEntries()
    {
        Seed();

        var page = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/service-log?date=2026-01-05&contains=not%20found&level=Error");

        Assert.Equal(1, page!["total"]!.GetValue<int>());
        var item = page["items"]!.AsArray().Single()!;
        Assert.Equal(127, item["agent"]!["exitCode"]!.GetValue<int>());
        Assert.Equal("Error", item["level"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("level=Loud")]
    [InlineData("date=yesterday")]
    [InlineData("sort=name")]
    [InlineData("from=notadate")]
    public async Task Get_ServiceLog_InvalidParameter_Returns400(string query)
    {
        var response = await _factory.Authorized().GetAsync("/api/service-log?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Mutation_IsWrittenToServiceLog_WithoutToken()
    {
        var client = _factory.Authorized();
        var marker = "LogMarker" + Guid.NewGuid().ToString("N")[..8];
        var response = await client.PostAsJsonAsync("/api/people", new { name = marker });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());

        var page = await client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=%2Fapi%2Fpeople&level=Information");

        Assert.True(page!["total"]!.GetValue<int>() >= 1);
        foreach (var file in Directory.GetFiles(LogFolder, "service-*.jsonl"))
        {
            Assert.DoesNotContain(_factory.Token, File.ReadAllText(file));
        }
    }
}
