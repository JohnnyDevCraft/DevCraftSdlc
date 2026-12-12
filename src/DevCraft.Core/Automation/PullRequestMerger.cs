using System.Text.Json.Nodes;

namespace DevCraft.Core.Automation;

/// <summary>
/// Reads the base branch's rules and sends the one merge request (WI-145 R24). Every request names the expected head. It
/// never bypasses a rule, never defers a merge and never deletes a branch.
/// </summary>
public sealed class PullRequestMerger(IShellRunner shell, string dataFolder)
{
    private const int RulesPage = 100;

    private const string EnqueueMutation = """
        mutation($id: ID!, $head: GitObjectID!) {
          enqueuePullRequest(input: { pullRequestId: $id, expectedHeadOid: $head }) { mergeQueueEntry { id } }
        }
        """;

    public TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Null when the rules cannot be read in full: then nothing is sent.</summary>
    public async Task<BranchRules?> ReadRulesAsync(PullRequestLocation pullRequest, string baseRef, CancellationToken cancellationToken = default)
    {
        var path = $"repos/{pullRequest.Owner}/{pullRequest.Name}/rules/branches/{Uri.EscapeDataString(baseRef)}?per_page={RulesPage}";
        var (result, _) = await RunAsync($"gh api --hostname {shell.Quote(pullRequest.Host)} {shell.Quote(path)}", cancellationToken);
        return result is { ExitCode: 0 } ? ParseRules(result.Output) : null;
    }

    internal static BranchRules? ParseRules(string output)
    {
        JsonArray? rules = null;
        // The operator's shell profile may print lines before the answer; some start with '[' too.
        for (var start = output.IndexOf('['); start >= 0 && rules is null; start = output.IndexOf('[', start + 1))
        {
            try
            {
                rules = JsonNode.Parse(output[start..]) as JsonArray;
            }
            catch (System.Text.Json.JsonException)
            {
                // Not the start of the answer.
            }
        }

        if (rules is null || rules.Count >= RulesPage || rules.Any(r => r is not JsonObject || r["type"] is null))
        {
            return null;
        }

        List<string>? methods = null;
        foreach (var allowed in rules.Where(r => (string?)r!["type"] == "pull_request").Select(r => r!["parameters"]?["allowed_merge_methods"]).OfType<JsonArray>())
        {
            // Several rule sets may apply; a method must be allowed by each.
            var names = allowed.Select(m => (string?)m ?? "").ToList();
            methods = methods is null ? names : methods.Intersect(names, StringComparer.OrdinalIgnoreCase).ToList();
        }

        bool Has(string type) => rules.Any(r => (string?)r!["type"] == type);
        return new BranchRules(Has("merge_queue"), Has("required_linear_history"), methods);
    }

    public async Task<MergeSendResult> SendAsync(MergeRequest request, CancellationToken cancellationToken = default)
    {
        var (result, error) = await RunAsync(request.Method == MergeMethod.Queue ? Enqueue(request) : Merge(request), cancellationToken);
        if (result is null)
        {
            return new MergeSendResult(false, Refused: false, error);
        }

        var queueErrors = request.Method == MergeMethod.Queue && PullRequestMonitor.JsonOf(result.Output)?["errors"] is JsonArray { Count: > 0 };
        if (result.ExitCode == 0 && !queueErrors)
        {
            return new MergeSendResult(true, false, null);
        }

        var text = PullRequestMonitor.Line(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error);
        return new MergeSendResult(false, Refused: true, text.Length == 0 ? $"gh exited with code {result.ExitCode}" : text);
    }

    private string Merge(MergeRequest request)
    {
        var method = request.Method switch
        {
            MergeMethod.Squash => "--squash",
            MergeMethod.Rebase => "--rebase",
            _ => "--merge",
        };
        return $"gh pr merge {shell.Quote(request.Poll.Url)} {method} --match-head-commit {shell.Quote(request.Head)}";
    }

    private string Enqueue(MergeRequest request)
    {
        var file = Path.Combine(Path.GetFullPath(dataFolder), "enqueue-pull-request.graphql");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, EnqueueMutation);
        return $"gh api graphql --hostname {shell.Quote(request.Poll.Location.Host)} -F query=@{shell.Quote(file)}"
               + $" -f id={shell.Quote(request.PullRequestId)} -f head={shell.Quote(request.Head)}";
    }

    /// <summary>A null result means it did not finish, so what it did is unknown.</summary>
    private async Task<(ShellResult? Result, string? Error)> RunAsync(string command, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            return (await shell.RunAsync(command, dataFolder, limit.Token), null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, $"gh did not answer within {TimeLimit.TotalSeconds:0} seconds");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, PullRequestMonitor.Line(exception.Message));
        }
    }
}
