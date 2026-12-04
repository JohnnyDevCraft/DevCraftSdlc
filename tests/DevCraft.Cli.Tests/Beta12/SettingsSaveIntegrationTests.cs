using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Settings;
using DevCraft.Core.Api;
using DevCraft.Core.Configuration;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-060 (integration): the saved AppConfig.json equals the original except for the edited path.</summary>
[Collection("Service")]
public sealed class SettingsSaveIntegrationTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public SettingsSaveIntegrationTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task SavedFileEqualsOriginalExceptEditedPath()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var before = (await harness.Client.GetSettingsJsonAsync()).Value!;
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["git.baseBranch"] = "release" });

        var outcome = new SettingsEditor(harness.Session(console), () => null).EditGroup(SettingsGroups.Containing("git.baseBranch"));

        Assert.True(outcome.Saved);
        var file = AppConfigStore.Load(Path.Combine(_factory.Root, "AppConfig.json"));
        var saved = JsonSerializer.SerializeToNode(file, DevCraftApiClient.Json)!.AsObject();
        var expected = before.DeepClone().AsObject();
        SettingsJson.Set(expected, "git.baseBranch", "release");
        Assert.True(JsonNode.DeepEquals(expected, saved), $"expected {expected.ToJsonString()}\nsaved {saved.ToJsonString()}");
    }
}
