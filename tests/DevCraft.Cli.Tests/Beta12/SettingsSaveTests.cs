using System.Text.Json.Nodes;
using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-060: saving keeps every value the form did not edit, masks secrets and names restart fields.</summary>
public sealed class SettingsSaveTests
{
    private static (FakeApi Api, FakeConsoleInteraction Console, SettingsEditor Editor) Create(FakeApi? api = null)
    {
        api ??= SettingsTestData.Api();
        var console = new FakeConsoleInteraction([]);
        var editor = new SettingsEditor(CliSessions.Create(api, console), () => null);
        return (api, console, editor);
    }

    private static void Edit(FakeConsoleInteraction console, params (string Path, string Value)[] edits) =>
        console.EnqueueFieldEdit(edits.ToDictionary(e => e.Path, e => e.Value));

    [Fact]
    public void UnshownKeysSurviveSave()
    {
        var (api, console, editor) = Create();
        Edit(console, ("api.port", "5600"));

        editor.EditGroup(SettingsGroups.Containing("api.port"));

        var sent = SettingsTestData.LastPut(api);
        Assert.Equal(14, (int)sent["logging"]!["retentionDays"]!);
        Assert.Equal("Debug", (string?)sent["logging"]!["minimumLevel"]);
        Assert.Equal("opus", (string?)sent["assist"]!["lastAgent"]!["model"]);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("{\"keep\":[1,2,3]}"), sent["unknownKey"]));
    }

    [Fact]
    public void OnlyEditedPathChanges()
    {
        var (api, console, editor) = Create();
        Edit(console, ("api.port", "5600"));

        editor.EditGroup(SettingsGroups.Containing("api.port"));

        var expected = SettingsTestData.Settings();
        expected["api"]!["port"] = 5600;
        Assert.True(JsonNode.DeepEquals(expected, SettingsTestData.LastPut(api)), SettingsTestData.LastPut(api).ToJsonString());
    }

    [Fact]
    public void ConcurrentServiceWriteSurvivesSave()
    {
        var gets = 0;
        var api = SettingsTestData.Api().On("GET", "/api/settings", _ =>
        {
            var settings = SettingsTestData.Settings();
            if (++gets > 1)
            {
                // The service saved assist.lastAgent (an Assist launch) while the form was open.
                settings["assist"]!["lastAgent"]!["model"] = "haiku";
            }

            return SettingsTestData.Ok(settings);
        });
        var (_, console, editor) = Create(api);
        Edit(console, ("git.baseBranch", "develop"));

        editor.EditGroup(SettingsGroups.Containing("git.baseBranch"));

        var sent = SettingsTestData.LastPut(api);
        Assert.True(gets >= 2);
        Assert.Equal("haiku", (string?)sent["assist"]!["lastAgent"]!["model"]);
        Assert.Equal("develop", (string?)sent["git"]!["baseBranch"]);
    }

    [Fact]
    public void DataFolderNamedAsRestart()
    {
        var (_, console, editor) = Create();
        Edit(console, ("dataFolder", "/other/data"));

        var outcome = editor.EditGroup(SettingsGroups.Containing("dataFolder"));

        Assert.Contains("dataFolder", outcome.RestartPaths);
        var text = string.Join('\n', console.StatusMessages);
        Assert.Contains("Data folder", text);
        Assert.Contains("token file", text);
        Assert.Contains("SQLite database", text);
    }

    [Fact]
    public void ConnectionPasswordMasked()
    {
        var (_, console, editor) = Create();
        console.EnqueueFieldEdit(new Dictionary<string, string>(), saved: false);

        editor.EditGroup(SettingsGroups.Containing("database.connectionString"));

        var field = console.FieldEditFields.Single().Single(f => f.Key == "database.connectionString");
        Assert.DoesNotContain("s3cr3t-pa55", field.InitialValue);
        Assert.Contains("Password=" + ConnectionStringMask.Mask, field.InitialValue);
        Assert.Contains("Server=db.local", field.InitialValue);
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains("s3cr3t-pa55"));
    }

    [Fact]
    public void UneditedConnectionSentUnchanged()
    {
        var (api, console, editor) = Create();
        var masked = ConnectionStringMask.Apply(SettingsTestData.StoredConnection);
        Edit(console, ("database.provider", "MySql"), ("database.connectionString", masked));

        editor.EditGroup(SettingsGroups.Containing("database.connectionString"));

        var sent = SettingsTestData.LastPut(api);
        Assert.Equal("MySql", (string?)sent["database"]!["provider"]);
        Assert.Equal(SettingsTestData.StoredConnection, (string?)sent["database"]!["connectionString"]);
    }

    [Fact]
    public void EditedConnectionKeepsMaskedPassword()
    {
        var (api, console, editor) = Create();
        var masked = ConnectionStringMask.Apply(SettingsTestData.StoredConnection).Replace("db.local", "db2.local");
        Edit(console, ("database.connectionString", masked));

        editor.EditGroup(SettingsGroups.Containing("database.connectionString"));

        Assert.Equal(SettingsTestData.StoredConnection.Replace("db.local", "db2.local"),
            (string?)SettingsTestData.LastPut(api)["database"]!["connectionString"]);
    }

    [Theory]
    [InlineData("api.port", "5600", "API port")]
    [InlineData("database.provider", "MySql", "Database provider")]
    [InlineData("automation.maxConcurrentAgents", "3", "Max concurrent agents")]
    [InlineData("automation.agentTimeoutMinutes", "30", "Agent timeout")]
    [InlineData("automation.loopIntervalSeconds", "30", "Loop interval")]
    [InlineData("shell.executable", "/bin/bash", "Shell executable")]
    [InlineData("git.baseBranch", "develop", "Base branch")]
    [InlineData("git.branchTemplate", "{type}/{ticket}", "Branch template")]
    [InlineData("builtInAgents.system", "Codex", "WorkItem Init agent system")]
    public void RestartFieldsNamed(string path, string value, string label)
    {
        var (_, console, editor) = Create();
        Edit(console, (path, value));

        var outcome = editor.EditGroup(SettingsGroups.Containing(path));

        Assert.Equal([path], outcome.RestartPaths);
        Assert.Contains(console.StatusMessages, m => m.Contains("restart", StringComparison.OrdinalIgnoreCase) && m.Contains(label));
        Assert.Contains(console.SelectTitles, t => t.Contains("restart", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("terminal.default", "iterm")]
    [InlineData("situation.scale", "sprint")]
    [InlineData("situation.summaryAgent.system", "Codex")]
    [InlineData("featureTypes", "bug, story")]
    public void LiveFieldsNotFlagged(string path, string value)
    {
        var (api, console, editor) = Create();
        Edit(console, (path, value));

        var outcome = editor.EditGroup(SettingsGroups.Containing(path));

        Assert.Single(api.Sent("PUT", "/api/settings"));
        Assert.Empty(outcome.RestartPaths);
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains("restart", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(console.SelectTitles, t => t.Contains("restart", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NothingEditedSendsNoPut()
    {
        var (api, console, editor) = Create();
        Edit(console, ("api.port", "5517"));

        editor.EditGroup(SettingsGroups.Containing("api.port"));

        Assert.Empty(api.Sent("PUT", "/api/settings"));
    }

    [Fact]
    public void InvalidNumberReopensFormAndSendsNothingUntilFixed()
    {
        var (api, console, editor) = Create();
        Edit(console, ("api.port", "not-a-port"));
        Edit(console, ("api.port", "5601"));

        editor.EditGroup(SettingsGroups.Containing("api.port"));

        Assert.Equal(2, console.FieldEditTitles.Count);
        Assert.Equal("not-a-port", console.FieldEditFields[1].Single(f => f.Key == "api.port").InitialValue);
        Assert.Equal(5601, (int)SettingsTestData.LastPut(api)["api"]!["port"]!);
    }

    [Fact]
    public void BranchVariablesAndFeatureTypesParsed()
    {
        var (api, console, editor) = Create();
        Edit(console, ("git.branchVariables", "user=jd; team=core"));

        editor.EditGroup(SettingsGroups.Containing("git.branchVariables"));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("{\"user\":\"jd\",\"team\":\"core\"}"), SettingsTestData.LastPut(api)["git"]!["branchVariables"]));
    }
}
