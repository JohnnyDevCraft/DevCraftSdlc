using DevCraft.Cli.Agents;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class FakeInteractiveProcessRunner : IInteractiveProcessRunner
{
    public List<(string CommandLine, string WorkingDirectory, string? PromptText)> Runs { get; } = [];

    public Action<string>? OnRun { get; set; }

    public int Run(string commandLine, string workingDirectory)
    {
        var promptFile = commandLine.Split(' ').Select(p => p.Trim('\'', '"')).FirstOrDefault(p => p.EndsWith(".md", StringComparison.Ordinal) && File.Exists(p));
        var text = promptFile is null ? FindPromptInMessage(commandLine) : File.ReadAllText(promptFile);
        Runs.Add((commandLine, workingDirectory, text));
        OnRun?.Invoke(workingDirectory);
        return 0;
    }

    private static string? FindPromptInMessage(string commandLine)
    {
        const string marker = "Read the file ";
        var index = commandLine.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var rest = commandLine[(index + marker.Length)..];
        var end = rest.IndexOf(" and follow", StringComparison.Ordinal);
        var path = end < 0 ? rest : rest[..end];
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}
