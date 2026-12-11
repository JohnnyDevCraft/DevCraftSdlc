using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.RepoGroups;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>TEST-069 (WI-143 R2.5, R4.4): a copy offers Open in VS Code / Open in Terminal by repo id; the lock line shows apart from availability.</summary>
public sealed class RepoGroupDetailScreenTests
{
    private static readonly Guid GroupId = Guid.NewGuid();
    private static readonly Guid RepoId = Guid.NewGuid();

    private static FakeApi Api(bool locked = false) => new FakeApi().On("GET", $"/api/repo-groups/{GroupId}/details", new RepoGroupDetailsView(GroupId, "Work", "/src/work", false, 1,
    [
        new RepoDetailRow(RepoId, Guid.NewGuid(), "Alpha", "api", "/src/work/api", "main", false, "main", false, 0, false, "origin/main", 0, 0, 0,
            RepoCleanupStatus.None, null, null, "Available", null, [], null),
    ], locked, locked ? DateTime.UtcNow : null, locked ? "release freeze" : null, locked ? "Locked" : null));

    [Fact]
    public void CopyOffersOpenActionsWithRepoId()
    {
        var api = Api().On("POST", "/api/launch", new { launched = true, message = "Opened /src/work/api in Terminal." });
        var console = new FakeConsoleInteraction([], [RepoGroupDetailScreen.OpenInTerminal]);
        console.EnqueueNavigation(NavigationIntent.Open, RepoId.ToString());

        new RepoGroupDetailScreen(CliSessions.Create(api, console)).Run(GroupId);

        Assert.Contains(RepoGroupDetailScreen.OpenInVsCode, console.SelectChoices[0]);
        var body = JsonNode.Parse(Assert.Single(api.Sent("POST", "/api/launch")).Body!)!;
        Assert.Equal("terminal", body["target"]!.GetValue<string>());
        Assert.Equal(RepoId, body["repoId"]!.GetValue<Guid>());
        Assert.Null(body["featureId"]);
        Assert.Contains("Opened /src/work/api in Terminal.", console.StatusMessages);
    }

    [Fact]
    public void LockedGroupShowsLockLineInTitle()
    {
        var console = new FakeConsoleInteraction([]);

        new RepoGroupDetailScreen(CliSessions.Create(Api(locked: true), console)).Run(GroupId);

        Assert.Contains("[Locked: release freeze]", console.NavigationOptions.Single().Title);
    }
}
