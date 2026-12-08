using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>Builds the shell command line that runs an agent with its prompt file on stdin (research R-6).</summary>
public static class AgentCommandBuilder
{
    public static string Build(AgentSystem system, string? model, string? thinkingLevel, string promptFile, IShellRunner shell, bool windows, Mcp.McpLaunch? mcp = null)
    {
        var parts = new List<string> { ExecutableToken(system, shell, windows) };
        AddMcp(parts, system, mcp, shell);
        if (!string.IsNullOrWhiteSpace(system.Arguments))
        {
            parts.Add(system.Arguments.Trim());
        }

        AddValue(parts, system.ModelArg, model, shell);
        AddValue(parts, system.ThinkingLevelArg, thinkingLevel, shell);
        var command = string.Join(' ', parts);
        return windows
            ? $"Get-Content -Raw -LiteralPath {shell.Quote(promptFile)} | {command}"
            : $"{command} < {shell.Quote(promptFile)}";
    }

    /// <summary>
    /// The command for an interactive session (RT-13): the system's interactive arguments, the model and thinking
    /// level, and a short opening message that points the agent at the prompt file.
    /// </summary>
    /// <param name="waitSettingsFile">
    /// The run's Claude Code hook settings, when <see cref="InputWaitSignal.Applies"/> (WI-133 TASK-037); the settings
    /// and the question-tool ban go right after the interactive arguments.
    /// </param>
    public static string BuildInteractive(AgentSystem system, string? model, string? thinkingLevel, string promptFile, IShellRunner shell, Mcp.McpLaunch? mcp = null, bool operatorPresent = false, string? waitSettingsFile = null)
    {
        var arguments = InteractiveArgumentsOf(system);
        var parts = new List<string> { ExecutableToken(system, shell, OperatingSystem.IsWindows()) };
        AddMcp(parts, system, mcp, shell);
        parts.Add(arguments);
        if (waitSettingsFile is not null)
        {
            parts.Add(InputWaitSignal.Arguments(waitSettingsFile, shell));
        }

        AddValue(parts, system.ModelArg, model, shell);
        AddValue(parts, system.ThinkingLevelArg, thinkingLevel, shell);
        parts.Add(shell.Quote(OpeningMessage(promptFile, operatorPresent)));
        return string.Join(' ', parts);
    }

    /// <summary>The system's interactive arguments, else the known system's; throws when there are none.</summary>
    public static string InteractiveArgumentsOf(AgentSystem system) =>
        !string.IsNullOrWhiteSpace(system.InteractiveArguments)
            ? system.InteractiveArguments.Trim()
            : AgentSystemScanner.KnownSystems.FirstOrDefault(k => string.Equals(k.Executable, Path.GetFileNameWithoutExtension(system.Executable), StringComparison.OrdinalIgnoreCase))?.InteractiveArguments
              ?? throw new InvalidOperationException($"{system.Name} has no interactive arguments. Set them on the agent system to run it in a console window.");

    /// <summary>
    /// The first message of an interactive session (WI-133 R1.4, R1.5). Only a session the operator drives says they are
    /// watching; a managed or unattended run is told to follow its prompt file and never to wait for an answer here.
    /// </summary>
    public static string OpeningMessage(string promptFile, bool operatorPresent) => operatorPresent
        ? $"Read the file {promptFile} and follow its instructions exactly. The operator is watching this session and may answer your questions here; when the step is done, report to DevCraft as the instructions say."
        : $"Read the file {promptFile} and follow its instructions exactly. This session may be unattended: do not wait for answers in this terminal; when the step is done, or something stays unresolved, report to DevCraft as the instructions say.";

    /// <summary>
    /// The resolved absolute path from the last scan when it still exists, else the bare executable (R10). A quoted
    /// path needs PowerShell's call operator.
    /// </summary>
    public static string ExecutableToken(AgentSystem system, IShellRunner shell, bool windows)
    {
        if (string.IsNullOrWhiteSpace(system.ResolvedPath) || !File.Exists(system.ResolvedPath))
        {
            return system.Executable;
        }

        var quoted = shell.Quote(system.ResolvedPath);
        return windows ? $"& {quoted}" : quoted;
    }

    /// <summary>The DevCraft MCP server for systems that take one on the command line, right after the executable.</summary>
    private static void AddMcp(List<string> parts, AgentSystem system, Mcp.McpLaunch? mcp, IShellRunner shell)
    {
        if (mcp?.AgentArguments(system, shell) is { Length: > 0 } arguments)
        {
            parts.Add(arguments);
        }
    }

    private static void AddValue(List<string> parts, string argument, string? value, IShellRunner shell)
    {
        if (string.IsNullOrWhiteSpace(argument) || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        parts.Add(argument.Contains("{value}", StringComparison.Ordinal)
            ? argument.Replace("{value}", shell.Quote(value), StringComparison.Ordinal)
            : $"{argument} {shell.Quote(value)}");
    }
}
