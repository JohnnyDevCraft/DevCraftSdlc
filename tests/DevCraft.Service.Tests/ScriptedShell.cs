using DevCraft.Core.Automation;

namespace DevCraft.Service.Tests;

/// <summary>A shell that never runs anything: <c>gh pr view</c> answers <see cref="PullRequestState"/>, everything else succeeds empty.</summary>
public sealed class ScriptedShell : IShellRunner
{
    public string PullRequestState { get; set; } = "OPEN";

    public List<string> Commands { get; } = [];

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        lock (Commands)
        {
            Commands.Add(commandLine);
        }

        return Task.FromResult(commandLine.StartsWith("gh pr view", StringComparison.Ordinal)
            ? new ShellResult(0, PullRequestState + "\n", "")
            : new ShellResult(0, "", ""));
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
