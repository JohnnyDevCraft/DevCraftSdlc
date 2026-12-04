using DevCraft.Cli.Board;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TASK-028: the feature conversation runs in the working copy with the database context as its prompt.</summary>
public sealed class FeatureConversationTests : IDisposable
{
    private readonly string _copy = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-talk-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_copy, recursive: true);

    [Fact]
    public void LaunchesInWorkingCopyWithContextPrompt()
    {
        var card = BoardTestData.Card("Talk feature", FeatureStatus.Implementation, workingCopy: _copy);
        var api = new FakeApi()
            .On("GET", $"/api/features/{card.Id}/context", new { feature = new { name = "Talk feature", marker = "context-marker-42" } })
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude Code", models: ["opus"]) })
            .On("GET", "/api/settings", new AppConfig());
        var console = new FakeConsoleInteraction([], ["Claude Code", "opus", "high"]);
        var tools = FeatureToolsForTests.Create();

        new FeatureConversation(CliSessions.Create(api, console), tools.Tools).Start(card);

        var run = Assert.Single(tools.Interactive.Runs);
        Assert.Equal(_copy, run.WorkingDirectory);
        Assert.Contains("context-marker-42", run.PromptText);
        Assert.Contains("Talk feature", run.PromptText);
        Assert.Single(api.Sent("GET", $"/api/features/{card.Id}/context"));
    }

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
