using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Answers every headless command with a scripted reply and keeps what it was asked to run.</summary>
public sealed class FakeShellRunner(Func<string, string, ShellResult> respond) : IShellRunner
{
    public List<(string CommandLine, string WorkingDirectory, string? Prompt)> Commands { get; } = [];

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        var start = commandLine.LastIndexOf('<');
        var prompt = start < 0 ? null : commandLine[(start + 1)..].Trim().Trim('\'', '"');
        Commands.Add((commandLine, workingDirectory, prompt is not null && File.Exists(prompt) ? File.ReadAllText(prompt) : null));
        return Task.FromResult(respond(commandLine, workingDirectory));
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
