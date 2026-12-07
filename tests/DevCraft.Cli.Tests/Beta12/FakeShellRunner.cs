using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Answers every headless command with a scripted reply and keeps what it was asked to run.</summary>
public sealed class FakeShellRunner(Func<string, string, ShellResult> respond) : IShellRunner
{
    private const string WindowsPromptPrefix = "Get-Content -Raw -LiteralPath '";

    public List<(string CommandLine, string WorkingDirectory, string? Prompt)> Commands { get; } = [];

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        var prompt = PromptFile(commandLine);
        Commands.Add((commandLine, workingDirectory, prompt is not null && File.Exists(prompt) ? File.ReadAllText(prompt) : null));
        return Task.FromResult(respond(commandLine, workingDirectory));
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";

    /// <summary>
    /// The prompt file a command line feeds to the agent, in either form <see cref="AgentCommandBuilder"/> builds: piped
    /// by <c>Get-Content</c> in PowerShell on Windows, or redirected with <c>&lt;</c> elsewhere.
    /// </summary>
    public static string? PromptFile(string commandLine)
    {
        if (commandLine.StartsWith(WindowsPromptPrefix, StringComparison.Ordinal))
        {
            var end = commandLine.IndexOf('\'', WindowsPromptPrefix.Length);
            return end < 0 ? null : commandLine[WindowsPromptPrefix.Length..end];
        }

        var start = commandLine.LastIndexOf('<');
        return start < 0 ? null : commandLine[(start + 1)..].Trim().Trim('\'', '"');
    }
}
