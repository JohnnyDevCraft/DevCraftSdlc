using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Core.Tests.Announce;

/// <summary>The one Announce setting: off by default for every installation, applied without a restart (WI-140 R9.1, C1).</summary>
public class AnnounceConfigTests
{
    // TEST-200
    [Fact]
    public void Merge_UpgradedConfigWithoutAnnounce_AddsDisabled()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        File.WriteAllText(path, """{ "Automation": { "MaxConcurrentAgents": 3 } }""");

        AppConfigStore.Merge(path);

        Assert.False(JsonNode.Parse(File.ReadAllText(path))!["Announce"]!["Enabled"]!.GetValue<bool>());
        Assert.False(AppConfigStore.Load(path).Announce.Enabled);
    }

    // TEST-201
    [Fact]
    public void NewAppConfig_AnnounceDisabledByDefault()
    {
        Assert.False(new AppConfig().Announce.Enabled);
    }

    // TEST-202
    [Fact]
    public void Normalize_NullAnnounce_Defaulted()
    {
        var config = AppConfigStore.Normalize(new AppConfig { Announce = null! });

        Assert.NotNull(config.Announce);
        Assert.False(config.Announce.Enabled);
    }

    [Fact]
    public void RestartRequired_OnlyAnnounceChanged_False()
    {
        var before = new AppConfig();
        var after = new AppConfig { Announce = new AnnounceSettings { Enabled = true } };

        Assert.False(AppConfigChanges.RestartRequired(before, after));
        Assert.True(after.Announce.Enabled);
        Assert.False(before.Announce.Enabled);
    }

    [Fact]
    public void RestartRequired_OtherFieldChanged_True()
    {
        var after = new AppConfig { Announce = new AnnounceSettings { Enabled = true } };
        after.Automation.MaxConcurrentAgents = 4;

        Assert.True(AppConfigChanges.RestartRequired(new AppConfig(), after));
    }

    // TEST-211
    [Fact]
    public void ApiReference_AnnounceRoutesListedWithoutApproval()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", [new("GET", "/api/announce/status"), new("POST", "/api/announce/test")]);

        Assert.Contains("| `GET /api/announce/status` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("| `POST /api/announce/test` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("Verified means the last playback finished without error", text, StringComparison.Ordinal);
    }
}
