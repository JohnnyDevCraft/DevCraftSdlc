namespace DevCraft.Cli.Tests.Beta12;

/// <summary>A git runner that fails as <see cref="ProcessGitRunner"/> does when git is not installed.</summary>
public sealed class ThrowingGitRunner : IGitRunner
{
    public TerminalProcessResult Run(string workingDirectory, IReadOnlyList<string> arguments) =>
        throw new InvalidOperationException("Git is not installed or is not on your PATH.");
}
