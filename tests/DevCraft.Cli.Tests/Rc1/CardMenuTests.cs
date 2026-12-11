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
}
