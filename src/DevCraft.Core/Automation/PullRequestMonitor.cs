using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Core.Automation;

/// <summary>
/// Reads one pull request with a single GraphQL query through the operator's <c>gh</c> (WI-145 R13). It only reads. An
/// answer that is incomplete, has errors or changed between two pages is a failure, never a partial result; only a merged
/// pull request is accepted with errors, because its branch may be gone.
/// </summary>
public sealed class PullRequestMonitor(IShellRunner shell, string dataFolder)
{
    public const string NotSignedInText = "gh is not signed in on this computer. Run \"gh auth login\".";
    public const string NotFoundText = "GitHub does not find this pull request, or this account cannot see it.";

    private const int MaxPages = 20;

    private const string Query = """
        query($owner: String!, $name: String!, $number: Int!, $head: String!, $after: String) {
          repository(owner: $owner, name: $name) {
            mergeCommitAllowed squashMergeAllowed rebaseMergeAllowed
            defaultBranchRef { name }
            pullRequest(number: $number) {
              id state isDraft isCrossRepository mergeable mergeStateStatus reviewDecision isInMergeQueue isMergeQueueEnabled
              autoMergeRequest { enabledAt }
              mergeCommit { oid }
              baseRefName headRefName headRefOid
              headRef { target { oid } }
              baseRef { target { oid } branchProtectionRule { requiresLinearHistory } compare(headRef: $head) { behindBy } }
              commits(last: 1) { nodes { commit { oid statusCheckRollup { state
                contexts(first: 100, after: $after) {
                  pageInfo { hasNextPage endCursor }
                  nodes { __typename ... on CheckRun { name status conclusion } ... on StatusContext { context state } }
                }
              } } } }
            }
          }
          rateLimit { remaining resetAt }
        }
        """;

    /// <summary>For one whole read, all pages together.</summary>
    public TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(30);

    /// <param name="branch">The Feature's branch, for the comparison with the base.</param>
    public async Task<PullRequestRead> ReadAsync(PullRequestLocation pullRequest, string branch, CancellationToken cancellationToken = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            return await ReadPagesAsync(pullRequest, branch, limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PullRequestRead.Failed(PullRequestReadFailure.TimedOut, $"GitHub did not answer within {TimeLimit.TotalSeconds:0} seconds.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return PullRequestRead.Failed(PullRequestReadFailure.Unreadable, Line(exception.Message));
        }
    }

    private async Task<PullRequestRead> ReadPagesAsync(PullRequestLocation pullRequest, string branch, CancellationToken cancellationToken)
    {
        var file = QueryFile();
        PullRequestSnapshot? whole = null;
        string? after = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var command = $"gh api graphql --hostname {shell.Quote(pullRequest.Host)} -F query=@{shell.Quote(file)}"
                          + $" -f owner={shell.Quote(pullRequest.Owner)} -f name={shell.Quote(pullRequest.Name)} -F number={pullRequest.Number} -f head={shell.Quote(branch)}"
                          + (after is null ? "" : $" -f after={shell.Quote(after)}");
            var result = await shell.RunAsync(command, dataFolder, cancellationToken);
            var json = JsonOf(result.Output);
            if (FailureOf(result, json) is { } failure)
            {
                return failure;
            }

            if (Parse(json!) is not { } snapshot)
            {
                return PullRequestRead.Failed(PullRequestReadFailure.Unreadable, "GitHub's answer is incomplete.");
            }

            if (whole is not null && (whole.HeadCommit != snapshot.HeadCommit || whole.State != snapshot.State || whole.Rollup != snapshot.Rollup))
            {
                return PullRequestRead.Failed(PullRequestReadFailure.Unreadable, "The pull request changed while DevCraft read it.");
            }

            whole = whole is null ? snapshot : whole with { Checks = [.. whole.Checks, .. snapshot.Checks] };
            after = NextPage(json!);
            if (after is null)
            {
                return new PullRequestRead(whole);
            }
        }

        return PullRequestRead.Failed(PullRequestReadFailure.Unreadable, "The pull request has more checks than DevCraft reads.");
    }

    /// <summary>The query goes through a file, so no shell ever interprets it.</summary>
    private string QueryFile()
    {
        var path = Path.Combine(Path.GetFullPath(dataFolder), "pull-request.graphql");
        if (!File.Exists(path) || File.ReadAllText(path) != Query)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Query);
        }

        return path;
    }

    /// <summary>The answer without what the operator's shell profile may print before it.</summary>
    internal static JsonNode? JsonOf(string output)
    {
        foreach (var start in new[] { output.IndexOf("{\"data\"", StringComparison.Ordinal), output.IndexOf("{\"errors\"", StringComparison.Ordinal), output.IndexOf('{') }.Where(i => i >= 0))
        {
            try
            {
                return JsonNode.Parse(output[start..]);
            }
            catch (JsonException)
            {
                // Try the next place it could start.
            }
        }

        return null;
    }

    private static PullRequestRead? FailureOf(ShellResult result, JsonNode? json)
    {
        var errors = json?["errors"] as JsonArray;
        var pullRequest = json?["data"]?["repository"]?["pullRequest"];
        // Without the branch there is no comparison: a merged pull request does not need one, an open one waits for it (R20).
        if (pullRequest is not null && ((string?)pullRequest["state"] == "MERGED" || (errors is { Count: > 0 } && errors.All(OnlyComparison))))
        {
            return null;
        }

        var types = errors?.Select(e => (string?)e?["type"]).ToList() ?? [];
        var text = Line(string.Join(" ", new[] { result.Error }.Concat(errors?.Select(e => (string?)e?["message"] ?? "") ?? [])));
        if (types.Contains("RATE_LIMITED") || text.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            return PullRequestRead.Failed(PullRequestReadFailure.RateLimited, "GitHub's rate limit is reached.", ResetOf(json));
        }

        if (result.ExitCode == 4 || text.Contains("gh auth login", StringComparison.OrdinalIgnoreCase) || text.Contains("HTTP 401", StringComparison.Ordinal))
        {
            return PullRequestRead.Failed(PullRequestReadFailure.NotSignedIn, NotSignedInText);
        }

        if (pullRequest is null && (types.Contains("NOT_FOUND") || (errors is null && json?["data"]?["repository"] is not null)))
        {
            return PullRequestRead.Failed(PullRequestReadFailure.NotFound, NotFoundText);
        }

        if (result.ExitCode != 0 || errors is { Count: > 0 } || pullRequest is null)
        {
            return PullRequestRead.Failed(PullRequestReadFailure.Unreadable, text.Length == 0 ? "GitHub's answer could not be read." : text);
        }

        return null;
    }

    private static bool OnlyComparison(JsonNode? error) =>
        error?["path"] is JsonArray { Count: > 0 } path && path[^1]?.ToString() == "compare";

    private static DateTime? ResetOf(JsonNode? json) =>
        DateTimeOffset.TryParse((string?)json?["data"]?["rateLimit"]?["resetAt"], System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var at)
            ? at.UtcDateTime
            : null;

    private static JsonNode? RollupOf(JsonNode? pullRequest) =>
        (pullRequest?["commits"]?["nodes"] as JsonArray)?.FirstOrDefault()?["commit"]?["statusCheckRollup"];

    private static string? NextPage(JsonNode json)
    {
        var info = RollupOf(json["data"]?["repository"]?["pullRequest"])?["contexts"]?["pageInfo"];
        return (bool?)info?["hasNextPage"] == true ? (string?)info["endCursor"] ?? throw new InvalidOperationException("GitHub gave no next page.") : null;
    }

    internal static PullRequestSnapshot? Parse(string json) => Parse(JsonNode.Parse(json)!);

    /// <summary>Null when something every pull request has is missing.</summary>
    private static PullRequestSnapshot? Parse(JsonNode json)
    {
        var repository = json["data"]?["repository"];
        var pullRequest = repository?["pullRequest"];
        if ((string?)pullRequest?["id"] is not { } id || (string?)pullRequest["state"] is not { } state
            || (string?)pullRequest["headRefOid"] is not { } head || !Git.CommitHash.IsFull(head)
            || (string?)pullRequest["headRefName"] is not { } headRef || (string?)pullRequest["baseRefName"] is not { } baseRef)
        {
            return null;
        }

        var commit = (pullRequest["commits"]?["nodes"] as JsonArray)?.FirstOrDefault()?["commit"];
        if (state != "MERGED" && (string?)commit?["oid"] != head)
        {
            // The checks belong to another commit than the head.
            return null;
        }

        var rollup = RollupOf(pullRequest);
        var checks = new List<PullRequestCheck>();
        foreach (var node in rollup?["contexts"]?["nodes"] as JsonArray ?? [])
        {
            checks.Add((string?)node?["__typename"] switch
            {
                "CheckRun" => new PullRequestCheck((string?)node["name"] ?? "unnamed check", CheckClassification.OfRun((string?)node["status"], (string?)node["conclusion"])),
                "StatusContext" => new PullRequestCheck((string?)node["context"] ?? "unnamed status", CheckClassification.OfContext((string?)node["state"])),
                _ => new PullRequestCheck("a check DevCraft cannot read", CheckResult.Unknown),
            });
        }

        return new PullRequestSnapshot(
            id,
            state,
            (bool?)pullRequest["isDraft"] ?? true,
            (bool?)pullRequest["isCrossRepository"] ?? true,
            (string?)pullRequest["mergeable"],
            (string?)pullRequest["mergeStateStatus"],
            (string?)pullRequest["reviewDecision"],
            baseRef,
            (string?)pullRequest["baseRef"]?["target"]?["oid"],
            (string?)repository!["defaultBranchRef"]?["name"],
            headRef,
            head,
            (string?)pullRequest["headRef"]?["target"]?["oid"],
            (int?)pullRequest["baseRef"]?["compare"]?["behindBy"],
            (string?)rollup?["state"],
            (string?)pullRequest["mergeCommit"]?["oid"],
            (bool?)pullRequest["isInMergeQueue"] ?? false,
            pullRequest["autoMergeRequest"] is not null,
            (bool?)repository["mergeCommitAllowed"] ?? false,
            (bool?)repository["squashMergeAllowed"] ?? false,
            (bool?)repository["rebaseMergeAllowed"] ?? false,
            checks,
            (bool?)pullRequest["isMergeQueueEnabled"] ?? false,
            (bool?)pullRequest["baseRef"]?["branchProtectionRule"]?["requiresLinearHistory"] ?? false);
    }

    /// <summary>One line without credentials, short enough for a status text.</summary>
    internal static string Line(string text)
    {
        var line = GitInspector.StripCredentials(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        return line.Length > 300 ? line[..300] + "…" : line;
    }
}
