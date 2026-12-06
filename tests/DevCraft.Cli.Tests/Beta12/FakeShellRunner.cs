using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Answers every headless command with a scripted reply and keeps what it was asked to run.</summary>
public sealed class FakeShellRunner(Func<string, string, ShellResult> respond) : IShellRunner
{
    public List<(string CommandLine, string WorkingDirectory, string? Prompt)> Commands { get; } = [];

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        var prompt = PromptFile(commandLine);
        Commands.Add((commandLine, workingDirectory, prompt is not null && File.Exists(prompt) ? File.ReadAllText(prompt) : null));
        return Task.FromResult(respond(commandLine, workingDirectory));
    }

    /// <summary>
    /// The prompt file the command feeds on stdin: <c>cmd &lt; 'file'</c> on Linux and macOS, and
    /// <c>Get-Content -Raw -LiteralPath 'file' | cmd</c> on Windows (see <c>AgentCommandBuilder.Build</c>).
    /// </summary>
    private static string? PromptFile(string commandLine)
    {
        const string windowsMarker = "Get-Content -Raw -LiteralPath ";
        if (commandLine.StartsWith(windowsMarker, StringComparison.Ordinal))
        {
            var rest = commandLine[windowsMarker.Length..];
            var pipe = rest.IndexOf(" | ", StringComparison.Ordinal);
            return (pipe < 0 ? rest : rest[..pipe]).Trim().Trim('\'', '"');
        }

        var start = commandLine.LastIndexOf('<');
        return start < 0 ? null : commandLine[(start + 1)..].Trim().Trim('\'', '"');
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
