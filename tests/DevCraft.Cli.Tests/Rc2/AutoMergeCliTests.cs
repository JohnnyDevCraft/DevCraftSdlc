using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Board;
using DevCraft.Cli.Projects;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc2;

/// <summary>
/// TEST-114 (WI-145 R6): the CLI reads and changes both automatic merge switches through their own calls, and shows the same
/// text as the desktop app for <c>tests/fixtures/auto-merge-display.json</c>.
/// </summary>
public sealed class AutoMergeCliTests
{
    private static readonly Guid ProjectId = Guid.NewGuid();

    private static JsonArray Rows() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(SourceTree.Root(), "tests", "fixtures", "auto-merge-display.json")))!["rows"]!.AsArray();

    private static FakeApi ProjectApi(bool autoMerge) => new FakeApi()
        .On("GET", $"/api/projects/{ProjectId}", new JsonObject { ["id"] = ProjectId, ["name"] = "Alpha", ["remoteRepoUrl"] = "", ["architecture"] = "", ["autoMerge"] = autoMerge })
        .On("PUT", $"/api/projects/{ProjectId}/auto-merge", new { ok = true, enabled = !autoMerge });

    [Fact]
    public void BoardAndDetailShowTheServersText()
    {
        foreach (JsonNode? row in Rows())
        {
            var view = row!["autoMerge"].Deserialize<AutoMergeView>(DevCraftApiClient.Json);
            var reasons = row["reasons"].Deserialize<List<AutoMergeReasonView>>(DevCraftApiClient.Json);
            var card = BoardTestData.Card("Solo", FeatureStatus.Approval) with { AutoMerge = view };

            Assert.Contains(row["board"]!.GetValue<string>(), BoardScreen.Badges(card));
            string detail = FeatureDetailView.Render(BoardTestData.Detail(card) with { AutoMergeReasons = reasons });
            foreach (JsonNode? line in row["detail"]!.AsArray())
            {
                Assert.Contains(line!.GetValue<string>(), detail, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void TheProjectSwitchIsAPrefilledFormWithItsOwnCall()
    {
        var api = ProjectApi(autoMerge: false);
        var console = new FakeConsoleInteraction([], [ProjectsMenu.AutoMerge, ProjectsMenu.Back]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["enabled"] = "yes" });

        new ProjectsMenu(CliSessions.Create(api, console), ProjectFlowsFactory.None).Open(ProjectId);

        Assert.Equal("no", Assert.Single(console.FieldEditFields.Single()).InitialValue);
        Assert.Empty(console.AskPrompts);
        var sent = Assert.Single(api.Sent("PUT", "/api/projects/"));
        Assert.EndsWith("/auto-merge", sent.Path, StringComparison.Ordinal);
        Assert.True(JsonNode.Parse(sent.Body!)!["enabled"]!.GetValue<bool>());
        Assert.Contains(console.StatusMessages, m => m == "Automatic merge: off");
    }

    [Theory]
    [InlineData("no", true)]
    [InlineData("perhaps", true)]
    [InlineData("yes", false)]
    public void AnUnchangedInvalidOrCancelledProjectSwitchSendsNothing(string value, bool saved)
    {
        var api = ProjectApi(autoMerge: false);
        var console = new FakeConsoleInteraction([], [ProjectsMenu.AutoMerge, ProjectsMenu.Back]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["enabled"] = value }, saved);

        new ProjectsMenu(CliSessions.Create(api, console), ProjectFlowsFactory.None).Open(ProjectId);

        Assert.Empty(api.Sent("PUT", "/api/projects/"));
    }

    private static SettingsSaveOutcome EditAutomation(FakeApi api, FakeConsoleInteraction console, Dictionary<string, string> values)
    {
        console.EnqueueFieldEdit(values);
        return new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.AutoMergeEnabled));
    }

    [Fact]
    public void TheMasterSwitchAloneSkipsTheGeneralSave()
    {
        var api = SettingsTestData.Api().On("PUT", "/api/settings/auto-merge", new { ok = true, enabled = true });
        var console = new FakeConsoleInteraction([]);

        var outcome = EditAutomation(api, console, new() { [SettingsGroups.AutoMergeEnabled] = "yes" });

        Assert.True(outcome.Saved);
        var sent = Assert.Single(api.Sent("PUT", "/api/settings"));
        Assert.Equal("/api/settings/auto-merge", sent.Path);
        Assert.True(JsonNode.Parse(sent.Body!)!["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public void TheMasterSwitchWithOtherEditsUsesBothCalls()
    {
        var api = SettingsTestData.Api().On("PUT", "/api/settings/auto-merge", new { ok = true, enabled = true });
        var console = new FakeConsoleInteraction([]);

        EditAutomation(api, console, new() { [SettingsGroups.AutoMergeEnabled] = "yes", ["automation.maxConcurrentAgents"] = "5" });

        var general = JsonNode.Parse(api.Sent("PUT", "/api/settings").Single(r => r.Path == "/api/settings").Body!)!;
        Assert.Equal(5, general["automation"]!["maxConcurrentAgents"]!.GetValue<int>());
        Assert.False(general["automation"]!["autoMergeEnabled"]!.GetValue<bool>());
        Assert.Single(api.Sent("PUT", "/api/settings/auto-merge"));
    }

    [Fact]
    public void AFailedMasterSwitchIsReported()
    {
        var api = SettingsTestData.Api().On("PUT", "/api/settings/auto-merge", new { error = "The disk is full." }, HttpStatusCode.InternalServerError);
        var console = new FakeConsoleInteraction([]);

        var outcome = EditAutomation(api, console, new() { [SettingsGroups.AutoMergeEnabled] = "yes" });

        Assert.False(outcome.Saved);
        Assert.DoesNotContain(console.StatusMessages, m => m.StartsWith("Settings saved", StringComparison.Ordinal));
    }

    /// <summary>TEST-515 (R34, R42): the evidence reads the same as in the desktop app, also once the Feature is Complete.</summary>
    [Fact]
    public void DetailShowsTheBuildAndTestEvidence()
    {
        string file = Path.Combine(SourceTree.Root(), "tests", "fixtures", "validation-display.json");
        foreach (JsonNode? row in JsonNode.Parse(File.ReadAllText(file))!["rows"]!.AsArray())
        {
            var validation = row!["validation"].Deserialize<ValidationView>(DevCraftApiClient.Json)!;
            string[] lines = [.. row["lines"]!.AsArray().Select(l => l!.GetValue<string>())];

            Assert.Equal(lines, ValidationLines.Of(validation));
            string detail = FeatureDetailView.Render(BoardTestData.Detail(BoardTestData.Card("Solo", FeatureStatus.Complete)) with { Validation = validation });
            Assert.All(lines, l => Assert.Contains(l, detail, StringComparison.Ordinal));
        }
    }
}
