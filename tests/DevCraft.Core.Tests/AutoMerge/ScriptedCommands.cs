using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>Stands in for the operator's shell: each command answers as scripted, and may run code first.</summary>
internal sealed class ScriptedCommands : IShellRunner
{
    public List<(string Command, string Folder)> Ran { get; } = [];

    public Func<string, string, CancellationToken, Task<ShellResult>> Answer { get; set; } = (_, _, _) => Task.FromResult(new ShellResult(0, "ok", ""));

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        Ran.Add((commandLine, workingDirectory));
        return Answer(commandLine, workingDirectory, cancellationToken);
    }

    public string Quote(string value) => "'" + value + "'";
}
