using DevCraft.Cli.Board;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>
/// TEST-070 (WI-143 R5.3, A10): Open in VS Code from the CLI is one HTTP call; the CLI starts no process of its own, so
/// nothing ever opens inside the CLI's terminal and the menu returns at once.
/// </summary>
public sealed class CliLaunchNonBlockingTests
{
    [Fact]
    public void LaunchReturnsImmediatelyAndStartsNoLocalProcess()
    {
        var card = BoardTestData.Card("Login API", FeatureStatus.Complete, workingCopy: "/g/api");
        var api = new FakeApi()
            .On("GET", $"/api/features/{card.Id}/launch-targets", new
            {
                featureId = card.Id,
                copies = new[] { new { repoId = Guid.NewGuid(), project = "api", path = "/g/api", own = true, exists = true } },
                vsCode = new { enabled = true },
                terminal = new { enabled = true },
            })
            .On("POST", "/api/launch", new { launched = true, message = "Opened." });
        var tools = FeatureToolsForTests.Create();
        var console = new FakeConsoleInteraction([], [FeatureActionEligibility.Label(FeatureAction.OpenInVsCode)]);

        new CardMenu(CliSessions.Create(api, console), tools.Tools).Run(card);

        Assert.Single(api.Sent("POST", "/api/launch"));
        Assert.Empty(tools.Shell.Commands);
        Assert.Empty(tools.Git.Calls);
        Assert.Empty(tools.Interactive.Runs);
        Assert.DoesNotContain(typeof(FeatureTools).GetProperties(), p => p.Name == "Opener");
    }
}
