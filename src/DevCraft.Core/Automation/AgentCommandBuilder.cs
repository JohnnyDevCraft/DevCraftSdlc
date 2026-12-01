using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>Builds the shell command line that runs an agent with its prompt file on stdin (research R-6).</summary>
public static class AgentCommandBuilder
{
    public static string Build(AgentSystem system, string? model, string? thinkingLevel, string promptFile, IShellRunner shell, bool windows)
    {
        var parts = new List<string> { system.Executable };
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
    public static string BuildInteractive(AgentSystem system, string? model, string? thinkingLevel, string promptFile, IShellRunner shell)
    {
        var arguments = !string.IsNullOrWhiteSpace(system.InteractiveArguments)
            ? system.InteractiveArguments.Trim()
            : AgentSystemScanner.KnownSystems.FirstOrDefault(k => string.Equals(k.Executable, Path.GetFileNameWithoutExtension(system.Executable), StringComparison.OrdinalIgnoreCase))?.InteractiveArguments
              ?? throw new InvalidOperationException($"{system.Name} has no interactive arguments. Set them on the agent system to run it in a console window.");

        var parts = new List<string> { system.Executable, arguments };
        AddValue(parts, system.ModelArg, model, shell);
        AddValue(parts, system.ThinkingLevelArg, thinkingLevel, shell);
        parts.Add(shell.Quote(OpeningMessage(promptFile)));
        return string.Join(' ', parts);
    }

    public static string OpeningMessage(string promptFile) =>
        $"Read the file {promptFile} and follow its instructions exactly. The operator is watching this session and may answer your questions here; when the step is done, report to DevCraft as the instructions say.";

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
