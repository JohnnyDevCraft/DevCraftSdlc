using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api.Contracts;
using System.Net;
using System.Text.Json.Nodes;

namespace DevCraft.Cli.Tests.Announce;

/// <summary>DevCraft Settings > DevCraft Announce matches the UI panel: toggle, Test Announcement and status (WI-140 R9.4).</summary>
public sealed class AnnounceCliTests
{
    private static AnnounceStatusResponse Status(string availability = "Detected", bool enabled = false, string? guidance = null) =>
        new(enabled, "macOS say", availability, availability == "Unavailable" ? "The say command was not found." : null, guidance, null, null);

    private static (AnnounceScreen Screen, FakeConsoleInteraction Console) Create(FakeApi api, IEnumerable<string> selections)
    {
        var console = new FakeConsoleInteraction([], selections);
        return (new AnnounceScreen(CliSessions.Create(api, console)), console);
    }

    // TEST-240
    [Fact]
    public void AnnounceEnabled_IsYesNo_NotRestart()
    {
        var field = SettingsGroups.Containing(SettingsGroups.AnnounceEnabled).Fields.Single(f => f.Path == SettingsGroups.AnnounceEnabled);

        Assert.Equal(SettingsFieldKind.YesNo, field.Kind);
        Assert.False(field.NeedsRestart);
        Assert.Equal("DevCraft Announce", SettingsGroups.Containing(SettingsGroups.AnnounceEnabled).Title);
    }

    // TEST-241
    [Fact]
    public void Save_OnlyAnnouncePathChanges_NoRestartOffer()
    {
        var api = SettingsTestData.Api();
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SettingsGroups.AnnounceEnabled] = "yes" });

        var outcome = new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.AnnounceEnabled));

        var expected = SettingsTestData.Settings();
        expected["announce"]!["enabled"] = true;
        Assert.True(JsonNode.DeepEquals(expected, SettingsTestData.LastPut(api)), SettingsTestData.LastPut(api).ToJsonString());
        Assert.Empty(outcome.RestartPaths);
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains("Restart", StringComparison.OrdinalIgnoreCase));
    }

    // TEST-242
    [Fact]
    public void ShowsStatusGuidanceAndActions()
    {
        var api = new FakeApi().On("GET", "/api/announce/status", Status("Unavailable", guidance: "Check /usr/bin/say."));
        var (screen, console) = Create(api, [AnnounceScreen.Back]);

        screen.Run();

        Assert.Equal("DevCraft Announce - Off", console.SelectTitles[0]);
        Assert.Equal(AnnounceScreen.Choices, console.SelectChoices[0]);
        string text = string.Join(Environment.NewLine, console.StatusMessages);
        Assert.Contains("Announce: off", text);
        Assert.Contains("Speech: macOS say", text);
        Assert.Contains("Availability: Unavailable: DevCraft cannot speak on this computer.", text);
        Assert.Contains("Reason: The say command was not found.", text);
        Assert.Contains("What to do: Check /usr/bin/say.", text);
        Assert.DoesNotContain(AnnounceScreen.Choices, c => c.Contains("voice", StringComparison.OrdinalIgnoreCase) || c.Contains("rate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DetectedAndVerified_AreWordedDistinctly()
    {
        Assert.NotEqual(AnnounceScreen.Availability("Detected"), AnnounceScreen.Availability("Verified"));
        Assert.Contains("finished without error", AnnounceScreen.Availability("Verified"));
        Assert.DoesNotContain("heard", AnnounceScreen.Availability("Verified"), StringComparison.OrdinalIgnoreCase);
    }

    // TEST-243
    [Fact]
    public void TestAction_Unavailable_ShowsGuidanceNoCall()
    {
        var api = new FakeApi().On("GET", "/api/announce/status", Status("Unavailable", guidance: "Check /usr/bin/say."));
        var (screen, console) = Create(api, [AnnounceScreen.TestChoice, AnnounceScreen.Back]);

        screen.Run();

        Assert.Empty(api.Sent("POST", "/api/announce/test"));
        Assert.Contains(console.StatusMessages, m => m.Contains("Check /usr/bin/say."));
    }

    [Fact]
    public void TestAction_Available_QueuesTest()
    {
        var api = new FakeApi()
            .On("GET", "/api/announce/status", Status())
            .On("POST", "/api/announce/test", Status(), HttpStatusCode.Accepted);
        var (screen, console) = Create(api, [AnnounceScreen.TestChoice, AnnounceScreen.Back]);

        screen.Run();

        Assert.Single(api.Sent("POST", "/api/announce/test"));
        Assert.Contains(AnnounceScreen.TestQueued, console.StatusMessages);
    }

    [Fact]
    public void EditChoice_OpensPrefilledForm()
    {
        var api = SettingsTestData.Api().On("GET", "/api/announce/status", Status());
        var (screen, console) = Create(api, [AnnounceScreen.EditChoice, AnnounceScreen.Back]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SettingsGroups.AnnounceEnabled] = "yes" });

        screen.Run();

        var field = Assert.Single(Assert.Single(console.FieldEditFields));
        Assert.Equal((SettingsGroups.AnnounceEnabled, "no"), (field.Key, field.InitialValue));
        Assert.True(SettingsTestData.LastPut(api)["announce"]!["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public void SettingsMenu_ListsDevCraftAnnounce()
    {
        Assert.Contains(SettingsMenu.Announce, SettingsMenu.Entries);
    }
}
