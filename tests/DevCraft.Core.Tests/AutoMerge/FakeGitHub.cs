using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>A <c>gh</c> that answers for a few pull requests in memory and records every command.</summary>
internal sealed class FakeGitHub : IShellRunner
{
    public Dictionary<int, PullRequestJson> PullRequests { get; } = new() { [7] = new PullRequestJson() };

    public List<string> Commands { get; } = [];

    public ShellResult Rules { get; set; } = new(0, "[]", "");

    /// <summary>What a merge request does; by default GitHub merges the pull request.</summary>
    public Func<PullRequestJson, ShellResult> OnMerge { get; set; } = pr =>
    {
        pr.State = "MERGED";
        pr.MergeCommit = new string('9', 40);
        return new ShellResult(0, "", "");
    };

    /// <summary>Runs before the n-th read (from 1) answers.</summary>
    public Action<int>? OnRead { get; set; }

    public int Reads { get; private set; }

    public IEnumerable<string> Merges => Commands.Where(c => c.StartsWith("gh pr merge", StringComparison.Ordinal) || c.Contains("enqueue-pull-request"));

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        Commands.Add(commandLine);
        if (commandLine.Contains("pull-request.graphql") && !commandLine.Contains("enqueue"))
        {
            Reads++;
            OnRead?.Invoke(Reads);
            var number = int.Parse(System.Text.RegularExpressions.Regex.Match(commandLine, @"number=(\d+)").Groups[1].Value);
            return Task.FromResult(new ShellResult(0, PullRequests[number].ToString(), ""));
        }

        if (commandLine.Contains("/rules/branches/"))
        {
            return Task.FromResult(Rules);
        }

        var target = System.Text.RegularExpressions.Regex.Match(commandLine, @"/pull/(\d+)") is { Success: true } match
            ? PullRequests[int.Parse(match.Groups[1].Value)]
            : PullRequests.First().Value;
        return Task.FromResult(OnMerge(target));
    }

    public string Quote(string value) => "'" + value + "'";
}
