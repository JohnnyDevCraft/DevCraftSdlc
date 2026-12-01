namespace DevCraft.Core.Automation;

public sealed record PullRequestResult(bool Ok, string? Url, string? Error);

/// <summary>Creates and updates pull requests with <c>gh</c> in the operator's shell (AU-10, AU-11, AU-26).</summary>
public sealed class PullRequestService(IShellRunner shell)
{
    public async Task<PullRequestResult> CreateAsync(
        string workingDirectory,
        string? baseBranch,
        string? headBranch,
        string title,
        string bodyFile,
        CancellationToken cancellationToken = default)
    {
        var command = $"gh pr create --title {shell.Quote(title)} --body-file {shell.Quote(bodyFile)}";
        if (!string.IsNullOrWhiteSpace(baseBranch))
        {
            command += $" --base {shell.Quote(baseBranch)}";
        }

        if (!string.IsNullOrWhiteSpace(headBranch))
        {
            command += $" --head {shell.Quote(headBranch)}";
        }

        var result = await RunAsync(command, workingDirectory, cancellationToken);
        if (result.ExitCode != 0)
        {
            return new PullRequestResult(false, null, Describe(result));
        }

        var url = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(line => line.StartsWith("http", StringComparison.OrdinalIgnoreCase));
        return url is null
            ? new PullRequestResult(false, null, "gh pr create did not print a pull request URL. " + Describe(result))
            : new PullRequestResult(true, url, null);
    }

    public async Task<PullRequestResult> EditAsync(
        string workingDirectory,
        string url,
        string title,
        string bodyFile,
        CancellationToken cancellationToken = default)
    {
        var command = $"gh pr edit {shell.Quote(url)} --title {shell.Quote(title)} --body-file {shell.Quote(bodyFile)}";
        var result = await RunAsync(command, workingDirectory, cancellationToken);
        return result.ExitCode == 0 ? new PullRequestResult(true, url, null) : new PullRequestResult(false, url, Describe(result));
    }

    public async Task<bool> IsMergedAsync(string workingDirectory, string url, CancellationToken cancellationToken = default)
    {
        var result = await RunAsync($"gh pr view {shell.Quote(url)} --json state --jq .state", workingDirectory, cancellationToken);
        return result.ExitCode == 0 && result.Output.Trim().Equals("MERGED", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<ShellResult> RunAsync(string command, string workingDirectory, CancellationToken cancellationToken)
    {
        try
        {
            return await shell.RunAsync(command, workingDirectory, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new ShellResult(-1, "", exception.Message);
        }
    }

    private static string Describe(ShellResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error;
        text = text.Trim();
        return $"gh exited with code {result.ExitCode}: {(text.Length > 2000 ? text[..2000] : text)}";
    }
}
