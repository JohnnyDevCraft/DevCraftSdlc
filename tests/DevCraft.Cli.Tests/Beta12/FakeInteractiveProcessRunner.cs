using DevCraft.Cli.Agents;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class FakeInteractiveProcessRunner : IInteractiveProcessRunner
{
    public List<(string CommandLine, string WorkingDirectory, string? PromptText)> Runs { get; } = [];

    /// <summary>The prompt file of each run, when the command line names one.</summary>
    public List<string> PromptFiles { get; } = [];

    public Action<string>? OnRun { get; set; }

    /// <summary>Thrown instead of running, as <see cref="System.Diagnostics.Process.Start(System.Diagnostics.ProcessStartInfo)"/> does when the shell is missing.</summary>
    public Exception? Throws { get; set; }

    public int ExitCode { get; set; }

    public int Run(string commandLine, string workingDirectory)
    {
        if (Throws is not null)
        {
            throw Throws;
        }

        var promptFile = commandLine.Split(' ').Select(p => p.Trim('\'', '"')).FirstOrDefault(p => p.EndsWith(".md", StringComparison.Ordinal) && File.Exists(p));
        if (promptFile is not null)
        {
            PromptFiles.Add(promptFile);
        }

        var text = promptFile is null ? FindPromptInMessage(commandLine) : File.ReadAllText(promptFile);
        Runs.Add((commandLine, workingDirectory, text));
        OnRun?.Invoke(workingDirectory);
        return ExitCode;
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
