using System.Collections.Concurrent;
using DevCraft.Core.Automation;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// A scripted shell for directive tests: each pull request URL has its own state, a URL can make <c>gh</c> fail as if it
/// were unavailable, and every command is recorded so a test can prove nothing else ran.
/// </summary>
public sealed class DirectiveShell : IShellRunner
{
    public const string Unavailable = "UNAVAILABLE";

    public ConcurrentDictionary<string, string> PullRequests { get; } = new();

    public ConcurrentQueue<string> Commands { get; } = new();

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        Commands.Enqueue(commandLine);
        if (!commandLine.StartsWith("gh pr view", StringComparison.Ordinal))
        {
            return Task.FromResult(new ShellResult(0, "", ""));
        }

        var state = PullRequests.FirstOrDefault(p => commandLine.Contains(p.Key, StringComparison.Ordinal)).Value ?? "OPEN";
        return Task.FromResult(state == Unavailable
            ? new ShellResult(127, "", "gh: command not found")
            : new ShellResult(0, state + "\n", ""));
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
