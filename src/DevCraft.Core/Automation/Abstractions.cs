using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>Everything needed to start one agent process.</summary>
public sealed record AgentLaunch(
    Guid RunId,
    AgentSystem System,
    string Model,
    string? ThinkingLevel,
    string WorkingDirectory,
    string PromptFile,
    string LogFile);

/// <summary>Starts agent processes in the operator's shell (RT-7) and watches them.</summary>
public interface IAgentLauncher
{
    /// <summary>Starts the agent and returns its process ID.</summary>
    int Start(AgentLaunch launch);

    bool IsAlive(int processId);

    void Stop(int processId);
}

public interface IGitInspector
{
    bool Exists(string path);

    /// <summary>True when the working copy has uncommitted changes (RG-14).</summary>
    bool IsDirty(string path);

    void Clone(string remote, string path);
}

public sealed record ShellResult(int ExitCode, string Output, string Error);

/// <summary>Runs a command line in the operator's shell with the profile loaded.</summary>
public interface IShellRunner
{
    Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default);

    /// <summary>Quotes one value for this shell.</summary>
    string Quote(string value);
}
