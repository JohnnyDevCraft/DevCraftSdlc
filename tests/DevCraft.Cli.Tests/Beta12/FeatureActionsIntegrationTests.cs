using System.Net;
using System.Net.Http.Json;
using DevCraft.Cli.Board;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TEST-019: card actions against the real service. Each CLI action runs on one Feature and the UI's call (same
/// path and payload as <c>api.service.ts</c>) on a twin Feature; the resulting state and log entries must match.
/// </summary>
[Collection("Service")]
public sealed class FeatureActionsIntegrationTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly CliIntegrationHarness _harness;
    private readonly GitSandbox _sandbox = new();

    public FeatureActionsIntegrationTests(ServiceFactory factory)
    {
        _factory = factory;
        _harness = new CliIntegrationHarness(factory);
    }

    public void Dispose()
    {
        _harness.Dispose();
        _sandbox.Dispose();
    }

    [Fact]
    public async Task UnblockCompleteReturnMoveCancelRelease()
    {
        await Compare(FeatureAction.Unblock, FeatureStatus.Research, ["use option B"], [],
            id => Ui($"/api/features/{id}/unblock", new { comment = "use option B" }), block: true);
        await Compare(FeatureAction.Complete, FeatureStatus.Approval, [], ["Yes"],
            id => UiConfirmed($"/api/features/{id}/complete", confirmed => new { confirmed }));
        await Compare(FeatureAction.Return, FeatureStatus.Approval, ["Add the tests"], [],
            id => Ui($"/api/features/{id}/return", new { comment = "Add the tests" }));
        await Compare(FeatureAction.MoveToApproval, FeatureStatus.Implementation, [], ["Yes"],
            id => UiConfirmed($"/api/features/{id}/move", confirmed => new { target = "Approval", confirmed }));
        await Compare(FeatureAction.MoveToComplete, FeatureStatus.Implementation, [], ["Yes"],
            id => UiConfirmed($"/api/features/{id}/move", confirmed => new { target = "Complete", confirmed }));
        await Compare(FeatureAction.Cancel, FeatureStatus.Implementation, [], ["Yes"],
            id => Ui($"/api/features/{id}/cancel", null));
        await Compare(FeatureAction.Release, FeatureStatus.Implementation, [], ["Yes"],
            id => Ui($"/api/features/{id}/release-copy", null), withCopy: true);
    }

    [Fact]
    public void ReleaseRefusedOffersMakeSafe()
    {
        var remote = _sandbox.CreateRemote("r" + Suffix());
        var folder = "copy-" + Suffix();
        var path = _sandbox.Clone(remote, folder);
        var branch = "john/story/WI-1-safe-" + Suffix();
        _sandbox.Must(path, "switch", "-c", branch);
        File.WriteAllText(Path.Combine(path, "work.txt"), "in progress\n");
        var id = Seed(FeatureStatus.Implementation, branch: branch, repoGroupPath: _sandbox.Root, folder: folder);
        var card = Card(id);
        var console = new FakeConsoleInteraction([], ["Yes", "Yes"]);

        var done = new FeatureActionRunner(_harness.Session(console)).Perform(FeatureAction.Release, card);

        Assert.True(done);
        Assert.Equal(FeatureActionRunner.ReleaseText(ReleasableFeature.From(card)), console.SelectTitles[0]);
        Assert.Contains($"has branch {branch} checked out", console.SelectTitles[1]);
        Assert.Contains($"git push -u origin {branch}", console.SelectTitles[1]);
        Assert.Equal(
            [$"/api/features/{id}/release-copy", $"/api/features/{id}/make-safe-release"],
            _harness.Recorder.Requests.Where(r => r.Method == "POST").Select(r => r.Path).ToArray());
        Assert.Null(Card(id).WorkingCopy);
        Assert.Contains(branch, _sandbox.Must(path, "ls-remote", "--heads", "origin"));
    }

    [Fact]
    public void ReleaseRefusedAndDeclinedChangesNothing()
    {
        var remote = _sandbox.CreateRemote("r" + Suffix());
        var folder = "copy-" + Suffix();
        var path = _sandbox.Clone(remote, folder);
        var branch = "john/story/WI-1-keep-" + Suffix();
        _sandbox.Must(path, "switch", "-c", branch);
        var id = Seed(FeatureStatus.Implementation, branch: branch, repoGroupPath: _sandbox.Root, folder: folder);
        var console = new FakeConsoleInteraction([], ["Yes", "No"]);

        var done = new FeatureActionRunner(_harness.Session(console)).Perform(FeatureAction.Release, Card(id));

        Assert.False(done);
        Assert.DoesNotContain(_harness.Recorder.Requests, r => r.Path.EndsWith("/make-safe-release", StringComparison.Ordinal));
        Assert.NotNull(Card(id).WorkingCopy);
        Assert.Equal(branch, _sandbox.Branch(path));
    }

    [Fact]
    public void CardRefreshesAfterAction()
    {
        var id = Seed(FeatureStatus.Implementation);
        var console = new FakeConsoleInteraction([], [FeatureActionEligibility.Label(FeatureAction.MoveToApproval), "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Open, id.ToString());

        new BoardScreen(FeatureToolsForTests.Create().Tools).Run(_harness.Session(console));

        Assert.Equal(2, _harness.Recorder.Requests.Count(r => r.Method == "GET" && r.Path.StartsWith("/api/board", StringComparison.Ordinal)));
        Assert.Equal(2, console.NavigationOptions.Count);
        var before = console.NavigationOptions[0].Items.Single(i => i.Id == id.ToString());
        var after = console.NavigationOptions[1].Items.Single(i => i.Id == id.ToString());
        Assert.Contains("| Implementation |", before.Label);
        Assert.Contains("| Approval |", after.Label);
    }

    private async Task Compare(FeatureAction action, FeatureStatus status, string[] edits, string[] selections, Func<Guid, Task> ui,
        bool block = false, bool withCopy = false)
    {
        var cli = Seed(status, block: block, withCopy: withCopy);
        var twin = Seed(status, block: block, withCopy: withCopy);
        var console = new FakeConsoleInteraction([], selections);
        foreach (var edit in edits)
        {
            console.EnqueueTextEdit(edit);
        }

        Assert.True(new FeatureActionRunner(_harness.Session(console)).Perform(action, Card(cli)), $"{action} did not go through: {string.Join(" | ", console.StatusMessages)}");
        await ui(twin);

        Assert.Equal(State(twin), State(cli));
    }

    private async Task Ui(string path, object? body)
    {
        using var client = _factory.Authorized();
        var response = body is null ? await client.PostAsync(path, null) : await client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>The UI's confirm flow: send unconfirmed, and on a 409 warning send again confirmed.</summary>
    private async Task UiConfirmed(string path, Func<bool, object> body)
    {
        using var client = _factory.Authorized();
        var first = await client.PostAsJsonAsync(path, body(false));
        if (first.StatusCode == HttpStatusCode.Conflict)
        {
            first = await client.PostAsJsonAsync(path, body(true));
        }

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
    }

    private string State(Guid id)
    {
        var detail = _harness.Client.GetFeatureAsync(id).GetAwaiter().GetResult().Value!;
        var card = detail.Card;
        var logs = detail.Logs.OrderBy(l => l.LogDate).Select(l => $"{l.Type}/{l.Status}/{l.Author}/{l.Content}");
        return $"{card.Status} active={card.IsActive} requested={card.RunRequested} copy={card.WorkingCopy is not null} " +
               $"workItem={_factory.WithDb(db => db.WorkItems.Single(w => w.Id == card.WorkItem.Id).Status)} logs=[{string.Join("; ", logs)}]";
    }

    private FeatureCard Card(Guid id) => _harness.Client.GetFeatureAsync(id).GetAwaiter().GetResult().Value!.Card;

    private Guid Seed(FeatureStatus status, bool block = false, bool withCopy = false, string? branch = null, string? repoGroupPath = null, string? folder = null)
    {
        var id = _factory.WithDb(db =>
        {
            var suffix = Suffix();
            var project = new Project { Name = "Actions" + suffix, RemoteRepoUrl = "https://example.test/a" };
            var item = new WorkItem { Name = "Action item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
            var feature = new Feature { Name = "Act on me", Status = status, Project = project, WorkItem = item, Branch = branch };
            if (withCopy || repoGroupPath is not null)
            {
                var group = new RepoGroup { Name = "G" + suffix, Path = repoGroupPath ?? Path.Combine(_factory.Root, "copies-" + suffix) };
                feature.Repo = new Repo { Project = project, RepoGroup = group, FolderName = folder ?? "p" };
            }

            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });
        if (block)
        {
            _factory.WithDb(db =>
            {
                new DevCraft.Core.Workflow.FeatureWorkflow(db, DevCraft.Core.SystemClock.Instance)
                    .Block(id, DevCraft.Core.Workflow.LogAuthor.Operator, "need input");
                return 0;
            });
        }

        return id;
    }

    private static string Suffix() => Guid.NewGuid().ToString("N")[..6];
}
