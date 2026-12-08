using System.Text.Json.Nodes;
using DevCraft.Core.Configuration;

namespace DevCraft.Core.Tests;

public class AppConfigStoreTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        using var directory = new TestDirectory();

        var config = AppConfigStore.Load(directory.File("AppConfig.json"));

        Assert.Equal(2, config.Automation.MaxConcurrentAgents);
        Assert.Equal(60, config.Automation.AgentTimeoutMinutes);
        Assert.Equal(DbProvider.Sqlite, config.Database.Provider);
        Assert.Equal(5517, config.Api.Port);
    }

    /// <summary>WI-133 R7.1: an existing install's AppConfig.json has no attempt limit; it loads as 2 and Merge adds it.</summary>
    [Fact]
    public void ConfigWithoutMaxBlockResolutionAttempts_LoadsDefault2()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        File.WriteAllText(path, """{ "Automation": { "MaxConcurrentAgents": 3, "AgentTimeoutMinutes": 45 } }""");

        var config = AppConfigStore.Load(path);
        AppConfigStore.Merge(path);

        Assert.Equal(2, config.Automation.MaxBlockResolutionAttempts);
        Assert.Equal(45, config.Automation.AgentTimeoutMinutes);
        Assert.Equal(2, JsonNode.Parse(File.ReadAllText(path))!["Automation"]!["MaxBlockResolutionAttempts"]!.GetValue<int>());
    }

    [Fact]
    public void Merge_ExistingValues_AreKeptAndNewKeysAdded()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        File.WriteAllText(path, """{ "Automation": { "MaxConcurrentAgents": 5 }, "Custom": "keep" }""");

        AppConfigStore.Merge(path);

        var json = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal(5, json["Automation"]!["MaxConcurrentAgents"]!.GetValue<int>());
        Assert.Equal(60, json["Automation"]!["AgentTimeoutMinutes"]!.GetValue<int>());
        Assert.Equal(5517, json["Api"]!["Port"]!.GetValue<int>());
        Assert.Equal("keep", json["Custom"]!.GetValue<string>());
    }

    [Fact]
    public void Merge_WritesBackupFirst()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        const string original = """{ "Automation": { "MaxConcurrentAgents": 3 } }""";
        File.WriteAllText(path, original);

        AppConfigStore.Merge(path);

        var backup = Directory.GetFiles(directory.Path, "AppConfig.json.*.bak").Single();
        Assert.Equal(original, File.ReadAllText(backup));
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        var config = new AppConfig();
        config.Git.BranchTemplate = "{user}/{type}/{ticket}-{description}";
        config.Git.BaseBranch = "main";

        AppConfigStore.Save(path, config);
        var loaded = AppConfigStore.Load(path);

        Assert.Equal("{user}/{type}/{ticket}-{description}", loaded.Git.BranchTemplate);
        Assert.Equal("main", loaded.Git.BaseBranch);
    }
}

public class AppConfigStoreMergeTests
{
    [Fact]
    public void Merge_NothingMissing_WritesNoBackup()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        AppConfigStore.Save(path, new AppConfig());

        AppConfigStore.Merge(path);

        Assert.Empty(Directory.GetFiles(directory.Path, "*.bak"));
    }

    [Fact]
    public void Merge_AddsBeta6Keys()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        File.WriteAllText(path, """{ "Situation": { "Enabled": true, "Scale": "weeks" } }""");

        AppConfigStore.Merge(path);

        var json = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal("", json["Situation"]!["SummaryAgent"]!["System"]!.GetValue<string>());
        Assert.Equal(14, json["Logging"]!["RetentionDays"]!.GetValue<int>());
        Assert.Equal(50, json["Logging"]!["MaxFileSizeMb"]!.GetValue<int>());
        Assert.Equal("Debug", json["Logging"]!["MinimumLevel"]!.GetValue<string>());
        Assert.Equal("", json["Terminal"]!["Default"]!.GetValue<string>());
        Assert.Equal("", json["Assist"]!["LastAgent"]!["System"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("Weeks", "weeks")]
    [InlineData("weeks", "weeks")]
    [InlineData("SPRINT", "sprint")]
    [InlineData("bogus", "weeks")]
    [InlineData("", "weeks")]
    public void Load_NormalizesSituationScale(string stored, string expected)
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        File.WriteAllText(path, $$"""{ "Situation": { "Scale": "{{stored}}" } }""");

        Assert.Equal(expected, AppConfigStore.Load(path).Situation.Scale);
    }

    [Fact]
    public void Save_NormalizesSituationScale()
    {
        using var directory = new TestDirectory();
        var path = directory.File("AppConfig.json");
        var config = new AppConfig();
        config.Situation.Scale = "Sprint";

        AppConfigStore.Save(path, config);

        Assert.Contains("\"Scale\": \"sprint\"", File.ReadAllText(path));
    }
}
