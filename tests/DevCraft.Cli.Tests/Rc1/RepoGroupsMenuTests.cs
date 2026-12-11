using DevCraft.Cli.Navigation;
using DevCraft.Cli.RepoGroups;
using DevCraft.Cli.Tests.Beta12;
using System.Text.Json.Nodes;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>Lock and Unlock in the CLI's Repo Group actions, and the locked marker on the list (WI-143 R4.1, R4.4, TEST-068, TEST-131).</summary>
public sealed class RepoGroupsMenuTests
{
    private static readonly Guid Open = Guid.NewGuid();
    private static readonly Guid Held = Guid.NewGuid();

    private static FakeApi Api() => new FakeApi().On("GET", "/api/repo-groups", new object[]
    {
        new { id = Open, name = "Main", path = "/src", forPrs = false, sortOrder = 0, isLocked = false, lockedAt = (string?)null, lockNote = (string?)null },
        new { id = Held, name = "Frozen", path = "/frozen", forPrs = false, sortOrder = 1, isLocked = true, lockedAt = "2026-12-11T09:00:00Z", lockNote = "release" },
    });

    [Fact]
    public void LockAndUnlockCallEndpoints()
    {
        var api = Api().On("POST", $"/api/repo-groups/{Open}/lock", new { id = Open }).On("POST", $"/api/repo-groups/{Held}/unlock", new { id = Held });
        var console = new FakeConsoleInteraction([], [RepoGroupsMenu.Lock, RepoGroupsMenu.Unlock, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Open, Open.ToString());
        console.EnqueueNavigation(NavigationIntent.Open, Held.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { [RepoGroupsMenu.NoteKey] = "release freeze" });

        new RepoGroupsMenu(CliSessions.Create(api, console)).Run();

        Assert.Equal("release freeze", JsonNode.Parse(Assert.Single(api.Sent("POST", $"/api/repo-groups/{Open}/lock")).Body!)!["note"]!.GetValue<string>());
        Assert.Single(api.Sent("POST", $"/api/repo-groups/{Held}/unlock"));
        Assert.Equal("", console.FieldEditFields.Single().Single().InitialValue);
        Assert.Contains(RepoGroupsMenu.Lock, console.SelectChoices[0]);
        Assert.Contains(RepoGroupsMenu.Unlock, console.SelectChoices[1]);
    }

    [Fact]
    public void ListMarksLockedGroups()
    {
        var console = new FakeConsoleInteraction([]);

        new RepoGroupsMenu(CliSessions.Create(Api(), console)).Run();

        var items = console.NavigationOptions.Single().Items;
        Assert.DoesNotContain("Locked", items.Single(i => i.Id == Open.ToString()).Label);
        Assert.Contains("[Locked]", items.Single(i => i.Id == Held.ToString()).Label);
    }
}
