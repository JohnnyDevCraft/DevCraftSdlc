using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Api;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// TEST-032: the group detail screen's Reset and Retry against the real service and real Git working copies (R4.3 to
/// R4.5). The CLI ends in the same state the UI's calls produce.
/// </summary>
[Collection("Service")]
public sealed class RepoResetIntegrationTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();
    private readonly CliIntegrationHarness _harness;

    public RepoResetIntegrationTests(ServiceFactory factory)
    {
        _factory = factory;
        _harness = new CliIntegrationHarness(factory);
    }

    public void Dispose()
    {
        _harness.Dispose();
        _sandbox.Dispose();
    }

    private sealed record Copy(Guid RepoId, Guid GroupId, string Path, Guid ProjectId);

    private Copy SeedCopy(string? branch = null)
    {
        var remote = _sandbox.CreateRemote("r" + Guid.NewGuid().ToString("N")[..6]);
        var folder = "copy-" + Guid.NewGuid().ToString("N")[..6];
        var path = _sandbox.Clone(remote, folder);
        if (branch is not null)
        {
            _sandbox.Must(path, "checkout", "-b", branch);
        }

        return _factory.WithDb(db =>
        {
            var project = new Project { Name = "Reset" + folder, RemoteRepoUrl = remote };
            var group = new RepoGroup { Name = "G" + folder, Path = _sandbox.Root };
            var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
            db.Repos.Add(repo);
            db.SaveChanges();
            return new Copy(repo.Id, group.Id, path, project.Id);
        });
    }

    private (Guid FeatureId, int Number) SeedHolder(Copy copy, string branch) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = "Item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var feature = new Feature { Name = "Reset me", Status = FeatureStatus.Implementation, ProjectId = copy.ProjectId, WorkItem = item, RepoId = copy.RepoId, Branch = branch };
        db.Features.Add(feature);
        db.SaveChanges();
        return (feature.Id, item.Number);
    });

    private void MarkFailed(Copy copy, string error) => _factory.WithDb(db =>
    {
        var repo = db.Repos.Single(r => r.Id == copy.RepoId);
        repo.CleanupStatus = RepoCleanupStatus.Failed;
        repo.CleanupError = error;
        repo.CleanupAt = DateTime.UtcNow;
        db.SaveChanges();
        return 0;
    });

    private static FakeConsoleInteraction Open(Copy copy, params string[] selections)
    {
        var console = new FakeConsoleInteraction([], selections);
        console.EnqueueNavigation(NavigationIntent.Open, copy.RepoId.ToString());
        return console;
    }

    private List<JsonNode> ResetBodies(Copy copy) => _harness.Recorder.Requests
        .Where(r => r.Method == "POST" && r.Path == $"/api/repos/{copy.RepoId}/reset")
        .Select(r => JsonNode.Parse(r.Body!)!).ToList();

    [Fact]
    public void PreviewConfirmSendsExpectedIds()
    {
        var copy = SeedCopy("john/feature/wi-31");
        var (featureId, _) = SeedHolder(copy, "john/feature/wi-31");
        var console = Open(copy, RepoGroupDetailScreen.Reset, "Yes");

        new RepoGroupDetailScreen(_harness.Session(console)).Run(copy.GroupId);

        Assert.Contains(_harness.Recorder.Requests, r => r.Method == "GET" && r.Path == $"/api/repos/{copy.RepoId}/reset-preview");
        var body = Assert.Single(ResetBodies(copy));
        Assert.True(body["confirmed"]!.GetValue<bool>());
        Assert.Equal([featureId], body["expectedFeatureIds"]!.AsArray().Select(id => id!.GetValue<Guid>()).ToArray());
        // The same end state as the UI's confirmed reset: the copy is back on its base branch.
        Assert.Equal("main", _sandbox.Branch(copy.Path));
        Assert.Equal(RepoCleanupStatus.None, _factory.WithDb(db => db.Repos.Single(r => r.Id == copy.RepoId).CleanupStatus));
    }

    [Fact]
    public void ChangedHoldersAsksAgain()
    {
        var copy = SeedCopy("john/feature/wi-32");
        Guid? lateHolder = null;
        var console = Open(copy, RepoGroupDetailScreen.Reset, "Yes", "Yes");
        // A Feature takes the copy after the preview was shown, before the operator confirms.
        console.OnSelect = (title, _) =>
        {
            if (lateHolder is null && title.StartsWith("Reset ", StringComparison.Ordinal))
            {
                lateHolder = SeedHolder(copy, "john/feature/wi-32").FeatureId;
            }
        };

        new RepoGroupDetailScreen(_harness.Session(console)).Run(copy.GroupId);

        var bodies = ResetBodies(copy);
        Assert.Equal(2, bodies.Count);
        Assert.Empty(bodies[0]["expectedFeatureIds"]!.AsArray());
        Assert.Equal([lateHolder!.Value], bodies[1]["expectedFeatureIds"]!.AsArray().Select(id => id!.GetValue<Guid>()).ToArray());
        Assert.Equal(2, console.SelectTitles.Count(t => t.StartsWith("Reset ", StringComparison.Ordinal)));
        Assert.Contains(console.StatusMessages, m => m.Contains("changed since the preview", StringComparison.Ordinal));
        Assert.Equal("main", _sandbox.Branch(copy.Path));
    }

    [Fact]
    public async Task RetryRefusedWithHolders()
    {
        var copy = SeedCopy("john/feature/wi-33");
        SeedHolder(copy, "john/feature/wi-33");
        MarkFailed(copy, "git checkout main failed.");
        var console = Open(copy, RepoGroupDetailScreen.RetryCleanup);

        new RepoGroupDetailScreen(_harness.Session(console)).Run(copy.GroupId);

        Assert.DoesNotContain(_harness.Recorder.Requests, r => r.Path == $"/api/repos/{copy.RepoId}/cleanup/retry");
        Assert.Contains(console.StatusMessages, m => m.StartsWith("The copy is held by Writes: WI-", StringComparison.Ordinal) && m.EndsWith("use Reset Repository, which shows the affected work.", StringComparison.Ordinal));
        Assert.Equal(RepoCleanupStatus.Failed, _factory.WithDb(db => db.Repos.Single(r => r.Id == copy.RepoId).CleanupStatus));
        // The service refuses the same call too, so the CLI matches what the UI would end with.
        var direct = await _harness.Client.RetryRepoCleanupAsync(copy.RepoId);
        Assert.Equal(ApiResultKind.Refused, direct.Kind);
        Assert.Contains("use Reset Repository", direct.Message);
    }

    [Fact]
    public void DetailShowsHoldersAndCleanupErrors()
    {
        var copy = SeedCopy("john/feature/wi-34");
        var (_, number) = SeedHolder(copy, "john/feature/wi-34");
        MarkFailed(copy, "git checkout main failed: local changes would be overwritten.");
        var console = Open(copy, RepoGroupDetailScreen.Back);

        new RepoGroupDetailScreen(_harness.Session(console)).Run(copy.GroupId);

        var row = console.NavigationOptions[0].Items.Single(i => i.Id == copy.RepoId.ToString());
        Assert.Contains("[cleanup Failed]", row.Label);
        Assert.Contains("[1 holder]", row.Label);
        Assert.Contains("john/feature/wi-34", row.Label);
        Assert.Contains("Folder: present", console.StatusMessages);
        Assert.Contains($"  Writes: WI-{number} Item / Reset me (Implementation) on john/feature/wi-34", console.StatusMessages);
        Assert.Contains("Cleanup error: git checkout main failed: local changes would be overwritten.", console.StatusMessages);
        Assert.Contains(console.StatusMessages, m => m.StartsWith("Cleanup: Failed", StringComparison.Ordinal));
    }
}
