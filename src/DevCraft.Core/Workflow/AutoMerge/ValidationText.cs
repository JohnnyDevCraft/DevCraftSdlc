using System.Text;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>The Feature log entry about a Build &amp; Test run: DevCraft's decision first, the agent's words last and marked as such (WI-145 R34).</summary>
public static class ValidationText
{
    public static string Of(ValidationPayload payload, IReadOnlyList<ValidationCommand> commands, string? failure)
    {
        var text = new StringBuilder();
        text.AppendLine(failure is null ? "Build & Test passed." : $"Build & Test failed: {failure}").AppendLine();
        text.AppendLine($"Validated: {payload.Branch} at {payload.Head}, merged with {payload.BaseBranch} at {payload.BaseCommit}.");
        if (commands.Count > 0)
        {
            text.AppendLine().AppendLine("Commands the agent chose and DevCraft ran:").AppendLine();
            foreach (var command in commands)
            {
                var result = command.Result == ValidationCommandResult.Exited ? $"exit code {command.ExitCode}" : command.Result?.ToString() ?? "unknown";
                text.AppendLine($"- {command.Kind}: `{command.Command}`: {result}");
            }
        }

        if (!string.IsNullOrWhiteSpace(payload.Comment))
        {
            text.AppendLine().AppendLine("The agent reported:").AppendLine().AppendLine(payload.Comment.Trim());
        }

        return text.ToString().TrimEnd();
    }
}
