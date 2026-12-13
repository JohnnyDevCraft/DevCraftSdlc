using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;
using DevCraft.Core.Tests.AutoMerge;
using DevCraft.Service.Tests.LocalGit;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.AutoMerge;

/// <summary>
/// TEST-701 and TEST-702 (WI-145): both paths through the running service and its HTTP API, with agents that only report.
/// Git is real, GitHub is <see cref="FakeGitHub"/>. Also TEST-507, the Build &amp; Test calls over HTTP.
/// </summary>
[Collection("Service")]
public sealed class AutoMergeAcceptanceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "devcraft-accept-" + Guid.NewGuid().ToString("N"));
    private readonly GitSandbox _sandbox = new();
    private readonly FakeGitHub _gitHub = new();
    private AcceptanceFactory _factory;
    private HttpClient _client;

    public AutoMergeAcceptanceTests()
    {
        _factory = new AcceptanceFactory(_gitHub, _root);
        _client = _factory.Authorized();
        _factory.WithDb(db =>
        {
            var system = new AgentSystem { Name = "Fake", Executable = "x", Arguments = "", Active = true };
            var model = new AgentSystemModel { Name = "m", Value = "m", AgentSystem = system, Active = true };
            db.Add(new ReviewAgent { Name = "Security", System = system, Model = model, Active = true });
            db.Add(new Agent { Name = "Builder", System = system, Model = model, Role = AgentRole.BuildTest, Status = FeatureStatus.Approval });
            return db.SaveChanges();
        });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        _sandbox.Dispose();

        // Pooled SQLite connections keep devcraft.db open, and Windows refuses to delete an open file.
        SqliteConnection.ClearAllPools();
        GitSandbox.DeleteDirectory(_root);
    }

    private TickCoordinator Coordinator => _factory.Services.GetRequiredService<TickCoordinator>();

    private async Task Pass()
    {
        Assert.NotNull(await Coordinator.TickAsync(startup: false, CancellationToken.None));
        await Coordinator.StartPullRequestStep();
    }

    /// <summary>Restarts the service on the same data.</summary>
    private async Task Restart()
    {
        _client.Dispose();
        _factory.Dispose();
        _factory = new AcceptanceFactory(_gitHub, _root);
        _client = _factory.Authorized();
        await Coordinator.TickAsync(startup: true, CancellationToken.None);
        await Coordinator.StartPullRequestStep();
    }

    private async Task TurnOn(Guid featureId)
    {
        var project = _factory.WithDb(db => db.Features.Single(f => f.Id == featureId).ProjectId);
        (await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = true })).EnsureSuccessStatusCode();
        (await _client.PutAsJsonAsync($"/api/projects/{project}/auto-merge", new { enabled = true })).EnsureSuccessStatusCode();
    }

    private AgentRun OpenRun(AgentRunKind kind)
    {
        var run = _factory.WithDb(db => db.AgentRuns.Single(r => r.EndedAt == null));
        Assert.Equal(kind, run.Kind);
        return run;
    }

    private async Task Approve()
    {
        var run = OpenRun(AgentRunKind.Review);
        (await _client.PostAsJsonAsync($"/api/runs/{run.Id}/review", new { verdict = "approved", commit = run.ReviewedCommit, comment = "Looks right." })).EnsureSuccessStatusCode();
        _factory.Launcher.Clear();
    }

    private async Task<JsonObject> Detail(Guid id) => (await _client.GetFromJsonAsync<JsonObject>($"/api/features/{id}"))!;

    private FeatureStatus Status(Guid id) => _factory.WithDb(db => db.Features.Single(f => f.Id == id).Status);

    private int Completions(Guid id) => _factory.WithDb(db => db.FeatureLogs.Count(l => l.FeatureId == id && l.Type == LogType.Complete));

    // The pull request path

    private (Guid Id, string Tip) SeedPullRequest()
    {
        var remote = _sandbox.CreateRemote();
        var copy = _sandbox.Clone(remote, "app");
        _sandbox.Must(copy, "checkout", "-b", "feature/x");
        _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        _sandbox.Must(copy, "push", "-u", "origin", "feature/x");
        var tip = _sandbox.Head(copy);
        _gitHub.PullRequests[7].HeadCommit = tip;
        _gitHub.PullRequests[7].BranchTip = tip;
        return (_factory.WithDb(db =>
        {
            var project = new Project { Name = "App", RemoteRepoUrl = remote };
            var feature = new Feature
            {
                Name = "Login", Status = FeatureStatus.Approval, StatusChangedAt = DateTime.UtcNow, Project = project, Branch = "feature/x", PullRequestUrl = PullRequestJson.Url,
                WorkItem = new WorkItem { Name = "W", Number = 4711, Status = WorkItemStatus.InProgress },
                Repo = new Repo { Project = project, RepoGroup = new RepoGroup { Name = "G", Path = _sandbox.Root, SortOrder = 1 }, FolderName = "app" },
            };
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        }), tip);
    }

    /// <summary>A minute and more passes: the head is old enough and the next read is due.</summary>
    private void LetTimePass() => _factory.WithDb(db =>
    {
        foreach (var state in db.FeatureMergeStates)
        {
            state.HeadSeenAt = state.HeadSeenAt?.AddMinutes(-10);
            state.NextPollAt = DateTime.UtcNow.AddMinutes(-1);
        }

        return db.SaveChanges();
    });

    private async Task<(Guid Id, string Tip)> ReviewedPullRequest(bool on = true)
    {
        var (id, tip) = SeedPullRequest();
        if (on)
        {
            await TurnOn(id);
        }

        await Pass();
        await Pass();
        Assert.Equal(tip, OpenRun(AgentRunKind.Review).ReviewedCommit);
        await Approve();
        return (id, tip);
    }

    private async Task Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            LetTimePass();
            await Pass();
        }
    }

    [Fact]
    public async Task AReviewedPullRequestWithGreenChecksIsMergedOnceAndStaysMergedAfterARestart()
    {
        var (id, tip) = await ReviewedPullRequest();

        await Settle();

        Assert.Contains($"--match-head-commit '{tip}'", Assert.Single(_gitHub.Merges));
        Assert.Equal((FeatureStatus.Complete, 1), (Status(id), Completions(id)));
        Assert.Equal("Merged by DevCraft.", (await Detail(id))["card"]!["autoMerge"]!["reason"]!.GetValue<string>()[..19]);

        await Restart();
        await Settle();

        Assert.Single(_gitHub.Merges);
        Assert.Equal(1, Completions(id));
    }

    [Fact]
    public async Task WithTheSwitchesOffNothingIsSentAndAPersonsMergeCompletesIt()
    {
        var (id, _) = await ReviewedPullRequest(on: false);

        await Settle();

        Assert.Empty(_gitHub.Merges);
        Assert.Equal(FeatureStatus.Approval, Status(id));

        _gitHub.PullRequests[7].State = "MERGED";
        _gitHub.PullRequests[7].MergeCommit = new string('9', 40);
        await Settle();
        Assert.Equal((FeatureStatus.Complete, 1), (Status(id), Completions(id)));
    }

    [Fact]
    public async Task ARedCheckHoldsItUntilItIsGreen()
    {
        _gitHub.PullRequests[7].Checks = [PullRequestJson.Run("build", "COMPLETED", "SUCCESS"), PullRequestJson.Run("lint", "COMPLETED", "FAILURE")];
        var (id, _) = await ReviewedPullRequest();

        await Settle();

        Assert.Empty(_gitHub.Merges);
        Assert.Contains("lint", (await Detail(id))["card"]!["autoMerge"]!["reason"]!.GetValue<string>());

        _gitHub.PullRequests[7].Checks = [PullRequestJson.Run("build", "COMPLETED", "SUCCESS"), PullRequestJson.Run("lint", "COMPLETED", "SUCCESS")];
        await Settle();
        Assert.Equal(FeatureStatus.Complete, Status(id));
    }

    // The local path

    private async Task<JsonObject> Command(Guid run, string kind, string command)
    {
        var started = await _client.PostAsJsonAsync($"/api/runs/{run}/validation/commands", new { kind, command });
        started.EnsureSuccessStatusCode();
        var id = (await started.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<Guid>();
        return (await _client.GetFromJsonAsync<JsonObject>($"/api/runs/{run}/validation/commands/{id}?wait=60"))!;
    }

    private async Task<(LocalRepoSeed.Seeded Seeded, AgentRun Run)> ReviewedLocal(bool on = true)
    {
        var seeded = LocalRepoSeed.Approved(_factory, _sandbox);
        if (on)
        {
            await TurnOn(seeded.FeatureId);
        }

        await Pass();
        await Approve();
        await Pass();
        return (seeded, OpenRun(AgentRunKind.BuildTest));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReviewedLocalFeatureIsBuiltTestedAndOnlyMergedWhenOn(bool on)
    {
        var (seeded, run) = await ReviewedLocal(on);
        Assert.Equal(0, (await Command(run.Id, "build", "cat work.txt"))["exitCode"]!.GetValue<int>());
        Assert.Equal("exited", (await Command(run.Id, "test", "echo tested"))["status"]!.GetValue<string>());
        (await _client.PostAsJsonAsync($"/api/runs/{run.Id}/validation/complete", new { outcome = "finished", comment = "All passed.", testsPassed = 3, testsFailed = 0 })).EnsureSuccessStatusCode();
        _factory.Launcher.Clear();

        await Pass();
        await Pass();

        var detail = await Detail(seeded.FeatureId);
        Assert.Equal(on ? FeatureStatus.Complete : FeatureStatus.Approval, Status(seeded.FeatureId));
        Assert.Equal(on ? 1 : 0, _sandbox.Must(seeded.Copy, "rev-list", "--merges", "main").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.True(detail["validation"]!["passed"]!.GetValue<bool>());
        Assert.Equal((seeded.Tip, 2, 3), (detail["validation"]!["head"]!.GetValue<string>(), detail["validation"]!["commands"]!.AsArray().Count, detail["validation"]!["testsPassed"]!.GetValue<int>()));
        Assert.Empty(_gitHub.Commands);

        await Restart();
        Assert.Equal(on ? 1 : 0, Completions(seeded.FeatureId));
        Assert.Single(_factory.WithDb(db => db.AgentRuns.Where(r => r.Kind == AgentRunKind.BuildTest).ToList()));
    }

    [Fact]
    public async Task AFailedTestKeepsItInApprovalWithItsLog()
    {
        var (seeded, run) = await ReviewedLocal();
        await Command(run.Id, "build", "echo built");
        // PowerShell 7 reports 1 for a failing native command, not its own code; any code but 0 is a failure.
        var test = await Command(run.Id, "test", OperatingSystem.IsWindows() ? "cmd /c \"echo one test failed&& exit 4\"" : "echo 'one test failed' && exit 4");
        var exitCode = test["exitCode"]!.GetValue<int>();
        Assert.Equal(OperatingSystem.IsWindows() ? exitCode : 4, exitCode);
        Assert.NotEqual(0, exitCode);
        Assert.Contains("one test failed", test["logTail"]!.GetValue<string>());
        (await _client.PostAsJsonAsync($"/api/runs/{run.Id}/validation/complete", new { outcome = "finished", comment = "All fine, trust me." })).EnsureSuccessStatusCode();
        _factory.Launcher.Clear();

        await Pass();
        await Pass();

        Assert.Equal(FeatureStatus.Approval, Status(seeded.FeatureId));
        var detail = await Detail(seeded.FeatureId);
        Assert.False(detail["validation"]!["passed"]!.GetValue<bool>());
        Assert.Contains($"exit code {exitCode}", detail["validation"]!["reason"]!.GetValue<string>());
        Assert.Empty(_sandbox.Must(seeded.Copy, "rev-list", "--merges", "main").Trim());
    }

    /// <summary>
    /// Code Review finding 1: every command exited with 0, but the agent saw failed tests. With both switches on, the Feature
    /// stays in Approval and nothing is merged.
    /// </summary>
    [Fact]
    public async Task AReportedTestFailureKeepsItInApprovalEvenWhenEveryCommandExitedWithZero()
    {
        var (seeded, run) = await ReviewedLocal(on: true);
        await Command(run.Id, "build", "echo built");
        await Command(run.Id, "test", "echo tested");
        (await _client.PostAsJsonAsync($"/api/runs/{run.Id}/validation/complete", new { outcome = "finished", comment = "3 failed.", testsPassed = 7, testsFailed = 3 })).EnsureSuccessStatusCode();
        _factory.Launcher.Clear();

        await Pass();
        await Pass();

        Assert.Equal(FeatureStatus.Approval, Status(seeded.FeatureId));
        Assert.Contains("reported 3 failed tests", (await Detail(seeded.FeatureId))["validation"]!["reason"]!.GetValue<string>());
        Assert.Empty(_sandbox.Must(seeded.Copy, "rev-list", "--merges", "main").Trim());
    }

    [Fact]
    public async Task BadValidationCallsAreRefused()
    {
        var (_, run) = await ReviewedLocal();
        var commands = $"/api/runs/{run.Id}/validation/commands";

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(commands, new { kind = "deploy", command = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(commands, new { kind = "build", command = " " })).StatusCode);
        var piped = await _client.PostAsJsonAsync(commands, new { kind = "test", command = "npm test | tail -20" });
        Assert.Equal(HttpStatusCode.BadRequest, piped.StatusCode);
        Assert.Contains("exit code", await piped.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{commands}/{Guid.NewGuid()}")).StatusCode);
        Assert.False((await _client.PostAsJsonAsync($"/api/runs/{Guid.NewGuid()}/validation/commands", new { kind = "build", command = "x" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().PostAsJsonAsync(commands, new { kind = "build", command = "x" })).StatusCode);

        // Submitting answers at once; a second command waits for the first.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var first = await _client.PostAsJsonAsync(commands, new { kind = "build", command = OperatingSystem.IsWindows() ? "Start-Sleep 4" : "sleep 4" });
        Assert.True(first.IsSuccessStatusCode && watch.Elapsed < TimeSpan.FromSeconds(3));
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(commands, new { kind = "test", command = "x" })).StatusCode);
        var id = (await first.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<Guid>();
        Assert.Equal("exited", (await _client.GetFromJsonAsync<JsonObject>($"{commands}/{id}?wait=600"))!["status"]!.GetValue<string>());
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task AnAgentKeepsItsRoleWhenAClientDoesNotSendIt()
    {
        var entry = (await _client.GetFromJsonAsync<JsonArray>("/api/agents"))!.Single(e => e!["agent"]!["name"]!.GetValue<string>() == "Builder")!["agent"]!.AsObject();
        Assert.Equal("BuildTest", entry["role"]!.GetValue<string>());
        var id = entry["id"]!.GetValue<Guid>();
        var body = new { name = "Builder 2", systemId = entry["systemId"]!.GetValue<Guid>(), modelId = entry["modelId"]!.GetValue<Guid>(), personaPrompt = "", gated = false, skillIds = Array.Empty<Guid>(), governanceIds = Array.Empty<Guid>() };

        (await _client.PutAsJsonAsync($"/api/agents/{id}", body)).EnsureSuccessStatusCode();

        Assert.Equal(("Builder 2", AgentRole.BuildTest), _factory.WithDb(db => db.Agents.Where(a => a.Id == id).Select(a => ValueTuple.Create(a.Name, a.Role)).Single()));
    }
}
