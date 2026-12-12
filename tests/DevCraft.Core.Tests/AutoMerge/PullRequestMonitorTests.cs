using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-301 (WI-145 R13): one GraphQL read through the operator's <c>gh</c>, with typed failures.</summary>
public sealed class PullRequestMonitorTests : IDisposable
{
    private readonly TestDirectory _folder = new();
    private readonly FakeShellRunner _shell = new();

    public void Dispose() => _folder.Dispose();

    private Task<PullRequestRead> Read(string url = PullRequestJson.Url) =>
        new PullRequestMonitor(_shell, _folder.Path).ReadAsync(PullRequestLocation.Parse(url)!, "feature/x");

    [Fact]
    public async Task ReadsTheWholeStateWithOneCall()
    {
        _shell.Enqueue(0, "profile noise\n" + new PullRequestJson());

        var read = await Read();

        Assert.Null(read.Failure);
        var snapshot = read.Snapshot!;
        Assert.Equal((PullRequestJson.Head, PullRequestJson.Base, 0), (snapshot.HeadCommit, snapshot.BaseCommit, snapshot.BehindBy));
        Assert.Equal("build", Assert.Single(snapshot.Checks).Name);
        var call = Assert.Single(_shell.Calls).Command;
        Assert.StartsWith("gh api graphql --hostname 'github.com' -F query=@", call);
        Assert.Contains("-f owner='o' -f name='r' -F number=7 -f head='feature/x'", call);
        Assert.Equal(snapshot, PullRequestSnapshot.FromJson(snapshot.ToJson()) with { Checks = snapshot.Checks });
    }

    [Fact]
    public async Task ReadsEveryPageOfChecks()
    {
        _shell.Enqueue(0, new PullRequestJson { NextPage = "c1" }.ToString());
        _shell.Enqueue(0, new PullRequestJson { Checks = [PullRequestJson.Run("last", "COMPLETED", "FAILURE")] }.ToString());

        var read = await Read();

        Assert.Equal(["build", "last"], read.Snapshot!.Checks.Select(c => c.Name));
        Assert.Contains("-f after='c1'", _shell.Calls[1].Command);
    }

    [Fact]
    public async Task AnUnreadPageMakesTheWholeReadUnusable()
    {
        _shell.Enqueue(0, new PullRequestJson { NextPage = "c1" }.ToString());
        _shell.Enqueue(1, "", "connection reset");

        Assert.Equal(PullRequestReadFailure.Unreadable, (await Read()).Failure);
    }

    [Fact]
    public async Task AHeadThatMovedBetweenPagesIsUnreadable()
    {
        _shell.Enqueue(0, new PullRequestJson { NextPage = "c1" }.ToString());
        _shell.Enqueue(0, new PullRequestJson { HeadCommit = new string('2', 40) }.ToString());

        Assert.Equal(PullRequestReadFailure.Unreadable, (await Read()).Failure);
    }

    [Theory]
    [InlineData(4, "", "To get started with GitHub CLI, please run: gh auth login", PullRequestReadFailure.NotSignedIn)]
    [InlineData(1, "", "gh: Bad credentials (HTTP 401)", PullRequestReadFailure.NotSignedIn)]
    [InlineData(1, "{\"data\":{\"repository\":null},\"errors\":[{\"type\":\"NOT_FOUND\",\"message\":\"Could not resolve\"}]}", "gh: Could not resolve", PullRequestReadFailure.NotFound)]
    [InlineData(0, "{\"errors\":[{\"type\":\"RATE_LIMITED\",\"message\":\"API rate limit exceeded\"}]}", "", PullRequestReadFailure.RateLimited)]
    [InlineData(1, "", "gh: API rate limit exceeded (HTTP 403)", PullRequestReadFailure.RateLimited)]
    [InlineData(127, "", "gh: command not found", PullRequestReadFailure.Unreadable)]
    [InlineData(0, "not json", "", PullRequestReadFailure.Unreadable)]
    [InlineData(0, "{\"data\":{\"repository\":{\"pullRequest\":null}}}", "", PullRequestReadFailure.NotFound)]
    public async Task FailuresAreTyped(int exit, string output, string error, PullRequestReadFailure failure)
    {
        _shell.Enqueue(exit, output, error);

        var read = await Read();

        Assert.Equal(failure, read.Failure);
        Assert.Null(read.Snapshot);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
    }

    [Fact]
    public async Task OnlyAMissingComparisonIsTolerated()
    {
        var errors = new JsonArray(new JsonObject { ["type"] = "NOT_FOUND", ["path"] = new JsonArray("repository", "pullRequest", "baseRef", "compare"), ["message"] = "No ref" });
        _shell.Enqueue(1, new PullRequestJson { Errors = errors, BehindBy = null }.ToString());
        Assert.Null((await Read()).Snapshot!.BehindBy);

        errors.Add(new JsonObject { ["path"] = new JsonArray("repository", "pullRequest", "commits"), ["message"] = "Something went wrong" });
        _shell.Enqueue(1, new PullRequestJson { Errors = errors, BehindBy = null }.ToString());
        Assert.Equal(PullRequestReadFailure.Unreadable, (await Read()).Failure);

        _shell.Enqueue(1, new PullRequestJson { Errors = errors, BehindBy = null, State = "MERGED", BranchTip = null }.ToString());
        Assert.Equal("MERGED", (await Read()).Snapshot!.State);
    }

    [Fact]
    public async Task ASlowReadTimesOut()
    {
        var monitor = new PullRequestMonitor(new HangingShell(), _folder.Path) { TimeLimit = TimeSpan.FromMilliseconds(50) };

        var read = await monitor.ReadAsync(PullRequestLocation.Parse(PullRequestJson.Url)!, "feature/x");

        Assert.Equal(PullRequestReadFailure.TimedOut, read.Failure);
    }

    [Theory]
    [InlineData("https://github.com/o/r/pull/7", "github.com", "o", "r", 7)]
    [InlineData("https://ghe.example.com/o/r.js/pull/12/files", "ghe.example.com", "o", "r.js", 12)]
    public void ParsesAPullRequestUrl(string url, string host, string owner, string name, int number) =>
        Assert.Equal(new PullRequestLocation(host, owner, name, number), PullRequestLocation.Parse(url));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://github.com/o/r/pull/7")]
    [InlineData("https://gitlab.com/o/r/-/merge_requests/3")]
    [InlineData("https://bitbucket.org/o/r/pull-requests/3")]
    [InlineData("https://github.com/o/r/pull/x")]
    [InlineData("https://github.com/o'; rm/r/pull/7")]
    [InlineData("https://token@github.com/o/r/pull/7")]
    public void RefusesAnythingElse(string? url) => Assert.Null(PullRequestLocation.Parse(url));

    private sealed class HangingShell : IShellRunner
    {
        public async Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new ShellResult(0, "", "");
        }

        public string Quote(string value) => value;
    }
}
