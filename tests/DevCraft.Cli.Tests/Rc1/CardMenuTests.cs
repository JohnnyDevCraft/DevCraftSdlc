using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Cli.Board;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>Open in VS Code / Open in Terminal from a card (WI-143 R5.1-R5.4, TEST-064 to TEST-066): through the service, never a local process.</summary>
public sealed class CardMenuTests
{
    private static readonly Guid Api = Guid.NewGuid();
    private static readonly Guid Web = Guid.NewGuid();

    private static object Targets(params object[] copies) => new
    {
        featureId = Guid.Empty,
        copies,
        vsCode = new { enabled = true, app = "Visual Studio Code", reason = (string?)null },
        terminal = new { enabled = true, app = "Terminal", reason = (string?)null },
    };

    private static object Copy(Guid repoId, string project, bool own) => new { repoId, project, path = "/g/" + project, own, exists = true };

    private static (FakeApi Api, FakeConsoleInteraction Console) Run(FakeApi api, params string[] selections)
    {
        var card = BoardTestData.Card("Login API", FeatureStatus.Implementation, workingCopy: "/g/api");
        api.On("GET", $"/api/features/{card.Id}/launch-targets", Targets(Copy(Api, "api", true)));
        var console = new FakeConsoleInteraction([], selections);
        new CardMenu(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(card);
        return (api, console);
    }

    [Fact]
    public void OpenInVsCodeCallsLaunchEndpointAndReturnsToMenu()
    {
        var (api, console) = Run(new FakeApi().On("POST", "/api/launch", new { launched = true, message = "Opened /g/api in Visual Studio Code." }),
            FeatureActionEligibility.Label(FeatureAction.OpenInVsCode));

        var body = JsonNode.Parse(Assert.Single(api.Sent("POST", "/api/launch")).Body!)!;
        Assert.Equal("vscode", body["target"]!.GetValue<string>());
        Assert.Equal(Api, body["repoId"]!.GetValue<Guid>());
        Assert.Contains("Opened /g/api in Visual Studio Code.", console.StatusMessages);
        Assert.DoesNotContain(console.SelectChoices[0], c => c == "Open working copy");
    }

    [Fact]
    public void OpenInTerminalFailureShowsMessageAndStays()
    {
        const string refusal = "The folder /g/api does not exist.";
        var (_, console) = Run(new FakeApi().On("POST", "/api/launch", new { error = refusal }, HttpStatusCode.Conflict),
            FeatureActionEligibility.Label(FeatureAction.OpenInTerminal));

        Assert.Contains(console.StatusMessages, m => m.Contains(refusal));
    }

    [Fact]
    public void MultiRepoAsksForCopyOwnFirst()
    {
        var card = BoardTestData.Card("Login API", FeatureStatus.Implementation, workingCopy: "/g/api");
        var api = new FakeApi()
            .On("GET", $"/api/features/{card.Id}/launch-targets", Targets(Copy(Web, "web", false), Copy(Api, "api", true)))
            .On("POST", "/api/launch", new { launched = true, message = "Opened." });
        var console = new FakeConsoleInteraction([], [FeatureActionEligibility.Label(FeatureAction.OpenInVsCode), "web  /g/web"]);

        new CardMenu(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(card);

        Assert.Equal(["api (this Feature)  /g/api", "web  /g/web", "Back"], console.SelectChoices[1]);
        Assert.Equal(Web, JsonNode.Parse(Assert.Single(api.Sent("POST", "/api/launch")).Body!)!["repoId"]!.GetValue<Guid>());
    }

    /// <summary>TEST-118 (WI-143 R10.2, R10.10): Merge Locally shows the service's preview, then confirms with the previewed commit.</summary>
    [Fact]
    public void MergeLocallyShowsPreviewThenConfirms()
    {
        var card = BoardTestData.Card("Solo", FeatureStatus.Approval, workingCopy: "/g/solo") with { LocalOnly = true, CanMergeLocally = true };
        var preview = new
        {
            ok = false, outcome = "Preview", message = "Merge feature/x at abc123 into main. A successful merge completes the Feature.",
            warning = "Merge feature/x at abc123 into main. A successful merge completes the Feature.", confirmationReasons = "MergeLocallyPreview",
            preview = new { repository = "/g/solo", featureBranch = "feature/x", baseBranch = "main", reviewedCommit = "abc123", tip = "abc123", method = "git merge --no-ff --no-edit", completesFeature = true },
            conflicts = Array.Empty<string>(),
        };
        var merged = new { ok = true, outcome = "Merged", message = "Merged feature/x into main locally. The Feature is Complete.", conflicts = Array.Empty<string>() };
        var api = new FakeApi().On("POST", $"/api/features/{card.Id}/merge-locally", body =>
            JsonNode.Parse(body!)!["confirmed"]!.GetValue<bool>()
                ? (HttpStatusCode.OK, System.Text.Json.JsonSerializer.Serialize(merged))
                : (HttpStatusCode.Conflict, System.Text.Json.JsonSerializer.Serialize(preview)));
        var console = new FakeConsoleInteraction([], [FeatureActionEligibility.Label(FeatureAction.MergeLocally), "Yes"]);

        new CardMenu(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(card);

        var sent = api.Sent("POST", $"/api/features/{card.Id}/merge-locally").Select(r => JsonNode.Parse(r.Body!)!).ToList();
        Assert.Equal(2, sent.Count);
        Assert.False(sent[0]["confirmed"]!.GetValue<bool>());
        Assert.True(sent[1]["confirmed"]!.GetValue<bool>());
        Assert.Equal("abc123", sent[1]["expectedCommit"]!.GetValue<string>());
        var question = console.SelectTitles[1];
        Assert.Contains("/g/solo", question);
        Assert.Contains("feature/x", question);
        Assert.Contains("main", question);
        Assert.Contains("abc123", question);
        Assert.Contains("git merge --no-ff --no-edit", question);
        Assert.Contains("completes the Feature", question);
        Assert.Contains("Merged feature/x into main locally. The Feature is Complete.", console.StatusMessages);
    }

    [Fact]
    public void MergeLocallyDeclinedSendsNothingMore()
    {
        var card = BoardTestData.Card("Solo", FeatureStatus.Approval, workingCopy: "/g/solo") with { LocalOnly = true, CanMergeLocally = true };
        var api = new FakeApi().On("POST", $"/api/features/{card.Id}/merge-locally",
            new { ok = false, outcome = "Preview", message = "m", warning = "m", preview = new { repository = "/g", featureBranch = "f", baseBranch = "main", tip = "t", method = "git merge --no-ff --no-edit", completesFeature = true }, conflicts = Array.Empty<string>() },
            HttpStatusCode.Conflict);
        var console = new FakeConsoleInteraction([], [FeatureActionEligibility.Label(FeatureAction.MergeLocally), "No"]);

        new CardMenu(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(card);

        Assert.Single(api.Sent("POST", $"/api/features/{card.Id}/merge-locally"));
    }

    /// <summary>WI-143 R10.7: Recheck merge is offered on a local-only Feature in Approval and reports the service's answer.</summary>
    [Fact]
    public void RecheckMergeReportsWhatTheServiceFound()
    {
        var card = BoardTestData.Card("Solo", FeatureStatus.Approval, workingCopy: "/g/solo") with { LocalOnly = true };
        var api = new FakeApi().On("POST", $"/api/features/{card.Id}/merge-locally/recheck",
            new { ok = true, outcome = "MergedManually", message = "feature/x is already on main: merged by hand.", conflicts = Array.Empty<string>() });
        var console = new FakeConsoleInteraction([], [CardMenu.RecheckMerge]);

        new CardMenu(CliSessions.Create(api, console), FeatureToolsForTests.Create().Tools).Run(card);

        Assert.Single(api.Sent("POST", $"/api/features/{card.Id}/merge-locally/recheck"));
        Assert.Contains("feature/x is already on main: merged by hand.", console.StatusMessages);
        Assert.DoesNotContain(CardMenu.RecheckMerge, CardMenu.Choices(BoardTestData.Card("Api", FeatureStatus.Approval), includeDetails: false));
    }
}
