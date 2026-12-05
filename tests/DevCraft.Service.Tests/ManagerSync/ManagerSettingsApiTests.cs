using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-050 and TEST-051: Manager settings defaults and validation (R1, R2, R5, R7).</summary>
[Collection("Service")]
public class ManagerSettingsApiTests
{
    [Fact]
    public async Task DefaultsAreOffAndDefaultOrigin()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var settings = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");

        Assert.True(settings!["useDefaultOrigin"]!.GetValue<bool>());
        Assert.Equal("https://manage.xelseor.com", settings["defaultOrigin"]!.GetValue<string>());
        Assert.Equal("https://manage.xelseor.com", settings["effectiveOrigin"]!.GetValue<string>());
        Assert.Null(settings["customOrigin"]);
        Assert.Equal(60, settings["intervalSeconds"]!.GetValue<int>());
        Assert.False(settings["directivesEnabled"]!.GetValue<bool>());
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", settings["installationKey"]!.GetValue<string>());
        Assert.Equal(Environment.MachineName, settings["installationName"]!.GetValue<string>());
        Assert.Equal("NotConnected", status!["status"]!.GetValue<string>());

        // The key and name are generated once and kept.
        var again = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        Assert.Equal(settings["installationKey"]!.GetValue<string>(), again!["installationKey"]!.GetValue<string>());
    }

    [Fact]
    public void DefaultOriginLiteralAppearsOnceInSource()
    {
        Assert.Equal("https://manage.xelseor.com", ManagerSyncDefaults.DefaultOrigin);
        var root = RepositoryRoot();
        var hits = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(path => File.ReadLines(path).Where(line => line.Contains("manage.xelseor.com", StringComparison.OrdinalIgnoreCase)).Select(line => (path, line)))
            .ToList();

        var hit = Assert.Single(hits);
        Assert.EndsWith("ManagerSyncDefaults.cs", hit.path);
    }

    [Theory]
    [InlineData("""{"useDefaultOrigin":false,"customOrigin":"http://manager.example.com"}""", "customOrigin")]
    [InlineData("""{"useDefaultOrigin":false,"customOrigin":"manager.example.com/path"}""", "customOrigin")]
    [InlineData("""{"useDefaultOrigin":false}""", "customOrigin")]
    [InlineData("""{"intervalSeconds":14}""", "intervalSeconds")]
    [InlineData("""{"intervalSeconds":86401}""", "intervalSeconds")]
    [InlineData("""{"installationName":"   "}""", "installationName")]
    public async Task ValidatesUrlAndInterval(string body, string field)
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var before = await client.GetStringAsync("/api/manager/settings");

        var response = await Put(client, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.False(string.IsNullOrWhiteSpace(json!["error"]?.GetValue<string>()));
        Assert.False(string.IsNullOrWhiteSpace(json["errors"]![field]?.GetValue<string>()));
        Assert.Equal(before, await client.GetStringAsync("/api/manager/settings"));
    }

    [Fact]
    public async Task ValidSettingsAreSavedWithTrailingSlashStripped()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();

        var response = await Put(client, """{"useDefaultOrigin":false,"customOrigin":"https://manager.example.com/","intervalSeconds":15,"directivesEnabled":true,"installationName":"Work Mac"}""");

        response.EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        Assert.False(saved!["useDefaultOrigin"]!.GetValue<bool>());
        Assert.Equal("https://manager.example.com", saved["customOrigin"]!.GetValue<string>());
        Assert.Equal("https://manager.example.com", saved["effectiveOrigin"]!.GetValue<string>());
        Assert.Equal(15, saved["intervalSeconds"]!.GetValue<int>());
        Assert.True(saved["directivesEnabled"]!.GetValue<bool>());
        Assert.Equal("Work Mac", saved["installationName"]!.GetValue<string>());

        (await Put(client, """{"intervalSeconds":86400}""")).EnsureSuccessStatusCode();
        var kept = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        Assert.Equal(86400, kept!["intervalSeconds"]!.GetValue<int>());
        Assert.Equal("https://manager.example.com", kept["customOrigin"]!.GetValue<string>());
    }

    [Fact]
    public async Task LoopbackHttpOriginOnlyWithTheTestSwitch()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        const string Body = """{"useDefaultOrigin":false,"customOrigin":"http://127.0.0.1:8123/"}""";
        var before = Environment.GetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable);
        try
        {
            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, null);
            Assert.Equal(HttpStatusCode.BadRequest, (await Put(client, Body)).StatusCode);

            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, "1");
            (await Put(client, Body)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.BadRequest, (await Put(client, """{"useDefaultOrigin":false,"customOrigin":"http://manager.example.com:8123"}""")).StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, before);
        }

        var saved = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        Assert.Equal("http://127.0.0.1:8123", saved!["effectiveOrigin"]!.GetValue<string>());
    }

    internal static Task<HttpResponseMessage> Put(HttpClient client, string body) =>
        client.PutAsync("/api/manager/settings", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "DevCraft.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("DevCraft.slnx not found above the test folder.");
    }
}
