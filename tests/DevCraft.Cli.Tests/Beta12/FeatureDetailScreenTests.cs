using System.Text.Json.Nodes;
using DevCraft.Cli.Board;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-018: Feature details and document editing (R2.4, R2.5).</summary>
public sealed class FeatureDetailScreenTests
{
    private static readonly FeatureCard Card = BoardTestData.Card(
        "Detail feature", FeatureStatus.Implementation, workingCopy: "/copies/alpha-1", branch: "john/story/WI-1-detail",
        pullRequestUrl: "https://github.com/o/r/pull/9", waitingForCopy: true);

    private static FeatureDetailResponse Detail() => BoardTestData.Detail(
        Card,
        docs:
        [
            new FeatureDocView(Guid.NewGuid(), FileType.WorkItemDossier, null, "Dossier text"),
            new FeatureDocView(Guid.NewGuid(), FileType.Spec, null, "Spec line 1\nSpec line 2"),
            new FeatureDocView(Guid.NewGuid(), FileType.Attachment, "notes-v1.md", "Old notes"),
        ],
        logs:
        [
            BoardTestData.Log(LogType.Start, "Implementation started", "Builder"),
            BoardTestData.Log(LogType.Comment, "Please add tests"),
        ],
        runs: [new AgentRun { Kind = AgentRunKind.StepAgent, Status = FeatureStatus.Implementation, Outcome = AgentRunOutcome.Completed }]);

    private static (FakeApi Api, FakeConsoleInteraction Console) Arrange(params string[] selections)
    {
        var api = new FakeApi()
            .On("GET", $"/api/features/{Card.Id}", Detail())
            .On("PUT", $"/api/features/{Card.Id}/docs/*", new { ok = true });
        return (api, new FakeConsoleInteraction([], selections));
    }

    private static void Run(FakeApi api, FakeConsoleInteraction console) =>
        new FeatureDetailScreen(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(Card.Id);

    [Fact]
    public void ShowsAllSections()
    {
        var (api, console) = Arrange(FeatureDetailScreen.Back);

        Run(api, console);

        var text = console.StatusMessages.Single();
        foreach (var expected in new[]
                 {
                     "Status: Implementation", "Project: Alpha", "Work item: WI-1 Work item one", "Branch: john/story/WI-1-detail",
                     "Working copy: /copies/alpha-1", "Pull request: https://github.com/o/r/pull/9", "Waiting for a working copy",
                     "The description", "Runs:", "StepAgent", "Completed", "History:", "Implementation started", "Comments:",
                     "Please add tests", "Documents:", "Work Item Dossier (1 lines, read-only)", "Spec (2 lines)", "Research (empty)",
                     "Attachments:", "notes-v1.md (read-only)",
                 })
        {
            Assert.Contains(expected, text);
        }
    }

    [Fact]
    public void EditSavesEditableDocType()
    {
        var (api, console) = Arrange(FeatureDetailScreen.EditDocument, "Spec", FeatureDetailScreen.Back);
        console.EnqueueTextEdit("New spec");

        Run(api, console);

        Assert.Equal("Spec line 1\nSpec line 2", console.TextEditInitialTexts.Single());
        var put = Assert.Single(api.Requests, r => r.Method != "GET");
        Assert.Equal("PUT", put.Method);
        Assert.Equal($"/api/features/{Card.Id}/docs/Spec", put.Path);
        Assert.Equal("New spec", JsonNode.Parse(put.Body!)!["contents"]!.GetValue<string>());
        Assert.Contains("Spec saved.", console.StatusMessages);
        Assert.Equal(2, api.Sent("GET", $"/api/features/{Card.Id}").Count());
    }

    [Fact]
    public void CancelDiscards()
    {
        var (api, console) = Arrange(FeatureDetailScreen.EditDocument, "Research", FeatureDetailScreen.Back);
        console.EnqueueTextEdit("Unsaved research", saved: false);

        Run(api, console);

        Assert.DoesNotContain(api.Requests, r => r.Method != "GET");
        Assert.Contains(FeatureDetailScreen.Discarded, console.StatusMessages);
    }

    [Fact]
    public void DossierAndAttachmentsReadOnly()
    {
        var (api, console) = Arrange(FeatureDetailScreen.EditDocument, FeatureDetailScreen.Back, FeatureDetailScreen.Back);

        Run(api, console);

        var editable = console.SelectChoices[1];
        Assert.Equal(["PRDossier", "Communication", "Spec", "Research", "Tasks", "Analysis", "Issues", "Results", FeatureDetailScreen.Back], editable.ToArray());
        Assert.DoesNotContain("Work Item Dossier", editable);
        Assert.DoesNotContain(editable, c => c.Contains("notes-v1.md") || c.Contains("Attachment"));
        Assert.DoesNotContain(api.Requests, r => r.Method != "GET");
    }

    [Fact]
    public void ViewShowsAttachmentReadOnly()
    {
        var (api, console) = Arrange(FeatureDetailScreen.ViewDocument, "Attachment 1: notes-v1.md", FeatureDetailScreen.Back);

        Run(api, console);

        Assert.Contains(console.StatusMessages, m => m.Contains("Old notes") && m.Contains("Read-only"));
        Assert.DoesNotContain(api.Requests, r => r.Method != "GET");
    }
}
