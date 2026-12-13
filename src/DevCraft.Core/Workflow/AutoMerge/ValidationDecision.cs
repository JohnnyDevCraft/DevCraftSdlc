using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// Decides whether a Build &amp; Test run proved the change (WI-145 R34, R35). Pure. Success needs a finished run with at least
/// one build and one test command, every one at exit code 0, on files nothing changed. The agent's words and counts never
/// help, but a test failure it reports always fails (Code Review finding 1); whatever is missing or unknown fails.
/// </summary>
public static class ValidationDecision
{
    /// <summary>Null when the validation passed, else why it failed.</summary>
    public static string? Failure(ValidationFacts facts)
    {
        if (facts.EndReason is AgentRunEndReason.Timeout || facts.RunOutcome is AgentRunOutcome.TimedOut)
        {
            return "The Build & Test run reached its time limit.";
        }

        if (facts.EndReason is AgentRunEndReason.ServiceStop or AgentRunEndReason.Restart)
        {
            return "The DevCraft service stopped during the Build & Test run.";
        }

        if (facts.RunOutcome is AgentRunOutcome.Canceled)
        {
            return "The Build & Test run was canceled.";
        }

        if (facts.AgentOutcome == "blocked")
        {
            return "The Build & Test agent could not find or run the commands it needs.";
        }

        if (facts.RunOutcome is not AgentRunOutcome.Completed || facts.AgentOutcome != "finished")
        {
            return "The Build & Test run ended without a report.";
        }

        if (facts.Commands.FirstOrDefault(c => c.Result != ValidationCommandResult.Exited || c.ExitCode is null) is { } unknown)
        {
            return $"The command `{unknown.Command}` did not end by itself, so its result is unknown.";
        }

        if (facts.Commands.FirstOrDefault(c => c.ExitCode != 0) is { } failed)
        {
            return $"The {failed.Kind.ToString().ToLowerInvariant()} command `{failed.Command}` failed with exit code {failed.ExitCode}.";
        }

        if (facts.ReportedTestsFailed is > 0 and var failedTests)
        {
            return $"The Build & Test agent reported {failedTests} failed tests, although every command exited with 0.";
        }

        if (facts.Commands.All(c => c.Kind != ValidationCommandKind.Build))
        {
            return "Nothing was built: DevCraft ran no build command.";
        }

        if (facts.Commands.All(c => c.Kind != ValidationCommandKind.Test))
        {
            return "Nothing was tested: DevCraft ran no test command.";
        }

        return facts switch
        {
            { FolderMoved: true } => "The validated folder no longer stands on the commit it was made for.",
            { TrackedChanges: true } => "The build or the tests changed tracked files.",
            { HeadChanged: true } => "The branch changed during the Build & Test run.",
            { BaseChanged: true } => "The base branch changed during the Build & Test run.",
            _ => null,
        };
    }
}
