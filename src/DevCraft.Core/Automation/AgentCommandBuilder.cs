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
