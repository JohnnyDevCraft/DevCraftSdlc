using DevCraft.Cli.Board;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TASK-028: the feature conversation runs in the working copy. WI-132 R4.4, TASK-182: its prompt names the
/// manifest and the reading rules instead of embedding the context JSON, so it stays bounded.
/// </summary>
public sealed class FeatureConversationTests : IDisposable
{
    private readonly string _copy = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-talk-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_copy, recursive: true);

    [Fact]
    public void LaunchesInWorkingCopyWithContextPrompt()
    {
        var card = BoardTestData.Card("Talk feature", FeatureStatus.Implementation, workingCopy: _copy);
        var api = new FakeApi()
            .On("GET", $"/api/features/{card.Id}/context", Manifest(card.Id, "rev-marker-42", new string('x', 500_000)))
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude Code", models: ["opus"]) })
            .On("GET", "/api/settings", new AppConfig());
        var console = new FakeConsoleInteraction([], ["Claude Code", "opus", "high"]);
        var tools = FeatureToolsForTests.Create();

        new FeatureConversation(CliSessions.Create(api, console), tools.Tools).Start(card);

        var run = Assert.Single(tools.Interactive.Runs);
        Assert.Equal(_copy, run.WorkingDirectory);
        Assert.Contains("rev-marker-42", run.PromptText);
        Assert.Contains("Talk feature", run.PromptText);
        Assert.Contains($"/api/features/{card.Id}/context", run.PromptText);
        Assert.Contains(FeatureManifestReadingRulesMarker, run.PromptText);
        Assert.DoesNotContain("```json", run.PromptText);
        Assert.DoesNotContain("xxxxxxxxxx", run.PromptText);
        Assert.True(run.PromptText!.Length < 5_000, $"prompt is {run.PromptText.Length} characters");
        Assert.Single(api.Sent("GET", $"/api/features/{card.Id}/context"));
    }

    /// <summary>WI-132 TEST-187 (R4.4): a Feature with 1,000,000 characters still gets a short prompt naming the manifest.</summary>
    [Fact]
    public void InitialPromptHasNoUnboundedJson()
    {
        var card = BoardTestData.Card("Huge feature", FeatureStatus.Implementation, workingCopy: _copy);
        var prompt = FeatureConversation.Prompt(card, Manifest(card.Id, "rev-1", new string('h', 1_000_000)));

        Assert.True(prompt.Length < 5_000, $"prompt is {prompt.Length} characters");
        Assert.Contains($"/api/features/{card.Id}/context", prompt);
        Assert.DoesNotContain("hhhhhhhhhh", prompt);
    }

    private const string FeatureManifestReadingRulesMarker = "never build paths";

    private static FeatureManifest Manifest(Guid id, string revision, string description) => new(
        FeatureManifest.CurrentSchemaVersion, revision, null, "Read every item ... Use the URLs given; never build paths.",
        new ManifestFeature(id, "Talk feature", new TextField(description), FeatureStatus.Implementation, 1, null, null, null, Guid.NewGuid(), Guid.NewGuid()),
        new ManifestWorkItem(Guid.NewGuid(), 1, "WI-1", "Item", new TextField(""), new TextField(""), new TextField(""), WorkItemSystem.AdHoc, null, null, AutomationLevel.Gated),
        new ManifestProject(Guid.NewGuid(), "P", new TextField(""), "https://example.test"),
        [], [], new ManifestLinks($"/api/features/{id}/context", $"/api/features/{id}/logs", null),
        new ManifestNextStep(null, null, null, false, false, ManifestNextStepDisposition.AwaitingPullRequest, ManifestNextStep.InformationalNote));

    [Fact]
    public void OpenWorkingCopyReplacesOpenFeatureDirectory()
    {
        var card = BoardTestData.Card("Open me", FeatureStatus.Implementation, workingCopy: _copy);
        var console = new FakeConsoleInteraction([], [CardMenu.OpenWorkingCopy]);
        var tools = FeatureToolsForTests.Create();

        new CardMenu(CliSessions.Create(new FakeApi(), console), tools.Tools).Run(card);

        Assert.Contains(CardMenu.OpenWorkingCopy, console.SelectChoices[0]);
        Assert.DoesNotContain(console.SelectChoices[0], c => c.Contains("Feature Directory", StringComparison.Ordinal));
        Assert.Equal([_copy], tools.Opener.Opened);
    }
}
