using System.Net;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-034: Update from remote on one copy shows the waiting status, then the result or the refusal (R4.6).</summary>
public sealed class UpdateFromRemoteCliTests
{
    private static readonly Guid GroupId = Guid.NewGuid();
    private static readonly Guid RepoId = Guid.NewGuid();

    private static FakeApi Api() => new FakeApi().On("GET", $"/api/repo-groups/{GroupId}/details", new RepoGroupDetailsView(GroupId, "Work", "/src/work", false, 1,
    [
        new RepoDetailRow(RepoId, Guid.NewGuid(), "Alpha", "api", "/src/work/api", "main", false, "main", false, 0, false, "origin/main", 0, 2, 0,
            RepoCleanupStatus.None, null, null, "Available", null, [], null),
    ]));

    private static FakeConsoleInteraction Console()
    {
        var console = new FakeConsoleInteraction([], [RepoGroupDetailScreen.Update]);
        console.EnqueueNavigation(NavigationIntent.Open, RepoId.ToString());
        return console;
    }

    [Fact]
    public void ShowsWaitingThenResult()
    {
        var api = Api().On("POST", $"/api/repos/{RepoId}/update", new { ok = true });
        var console = Console();

        new RepoGroupDetailScreen(CliSessions.Create(api, console)).Run(GroupId);

        Assert.Single(api.Sent("POST", $"/api/repos/{RepoId}/update"));
        int waiting = console.StatusMessages.FindIndex(m => m.StartsWith("Updating /src/work/api from remote", StringComparison.Ordinal));
        int done = console.StatusMessages.IndexOf("/src/work/api was updated from remote.");
        Assert.True(waiting >= 0 && done > waiting, string.Join(" | ", console.StatusMessages));
        Assert.Empty(api.Sent("POST", "/api/repos/update-all"));
    }

    [Fact]
    public void ShowsRefusalText()
    {
        const string refusal = "The copy has uncommitted changes. Commit or stash them, then try again.";
        var api = Api().On("POST", $"/api/repos/{RepoId}/update", new { ok = false, error = refusal }, HttpStatusCode.Conflict);
        var console = Console();

        new RepoGroupDetailScreen(CliSessions.Create(api, console)).Run(GroupId);

        Assert.Equal(refusal, console.StatusMessages.Last());
        Assert.DoesNotContain("/src/work/api was updated from remote.", console.StatusMessages);
    }
}
