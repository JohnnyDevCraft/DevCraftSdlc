using System.Text.Json.Nodes;
using DevCraft.Cli.Board;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>WI-132 TEST-146, TASK-136: the CLI shows resolution state and resolves or reopens through a Terminal.Gui form.</summary>
public sealed class FeatureDetailViewResolutionTests
{
    private static readonly FeatureCard Card = BoardTestData.Card("Resolve feature", FeatureStatus.Implementation);

    private static readonly FeatureLogView Open = BoardTestData.Log(LogType.Comment, "Null check missing", "Reviewer") with { Iteration = 2 };

    private static readonly FeatureLogView Done = BoardTestData.Log(LogType.Comment, "Rename the method", "Reviewer") with
    {
        Iteration = 1, ResolvedAt = DateTime.UtcNow, ResolvedBy = "Agent", ResolutionNote = "Renamed in Parser.cs",
    };

    private static (FakeApi Api, FakeConsoleInteraction Console) Arrange(params string[] selections)
    {
        var api = new FakeApi()
            .On("GET", $"/api/features/{Card.Id}", BoardTestData.Detail(Card, logs: [Open, Done]))
            .On("POST", $"/api/features/{Card.Id}/logs/*", new { id = Guid.NewGuid(), resolved = true });
        return (api, new FakeConsoleInteraction([], selections));
    }

    private static void Run(FakeApi api, FakeConsoleInteraction console) =>
        new FeatureDetailScreen(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(Card.Id);

    [Fact]
    public void ShowsIterationAndResolutionState()
    {
        var text = FeatureDetailView.Render(BoardTestData.Detail(Card, logs: [Open, Done]));

        Assert.Contains("iteration 2 · unresolved", text);
        Assert.Contains("iteration 1 · resolved by Agent: Renamed in Parser.cs", text);
    }

    [Fact]
    public void ResolveUsesTerminalGuiFormAndSendsNote()
    {
        var (api, console) = Arrange(FeatureDetailScreen.ResolveEntry, FeatureDetailScreen.EntryLabel(Open), FeatureDetailScreen.Back);
        console.EnqueueTextEdit("Added the null check");

        Run(api, console);

        Assert.Equal("", Assert.Single(console.TextEditInitialTexts));
        Assert.DoesNotContain(FeatureDetailScreen.EntryLabel(Done), console.SelectChoices[1]);
        var post = Assert.Single(api.Requests, r => r.Method == "POST");
        Assert.Equal($"/api/features/{Card.Id}/logs/{Open.Id}/resolve", post.Path);
        Assert.Equal("Added the null check", JsonNode.Parse(post.Body!)!["note"]!.GetValue<string>());
    }

    [Fact]
    public void ResolveWithEmptyNoteSendsNothing()
    {
        var (api, console) = Arrange(FeatureDetailScreen.ResolveEntry, FeatureDetailScreen.EntryLabel(Open), FeatureDetailScreen.Back);
        console.EnqueueTextEdit("   ");

        Run(api, console);

        Assert.DoesNotContain(api.Requests, r => r.Method == "POST");
        Assert.Contains(FeatureDetailScreen.Discarded, console.StatusMessages);
    }

    [Fact]
    public void ReopenOffersResolvedEntries()
    {
        var (api, console) = Arrange(FeatureDetailScreen.ReopenEntry, FeatureDetailScreen.EntryLabel(Done), FeatureDetailScreen.Back);

        Run(api, console);

        Assert.DoesNotContain(FeatureDetailScreen.EntryLabel(Open), console.SelectChoices[1]);
        var post = Assert.Single(api.Requests, r => r.Method == "POST");
        Assert.Equal($"/api/features/{Card.Id}/logs/{Done.Id}/reopen", post.Path);
    }
}
