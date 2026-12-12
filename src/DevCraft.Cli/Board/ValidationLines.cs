using System.Globalization;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>The Build &amp; Test evidence as lines, the same as the desktop app's for <c>tests/fixtures/validation-display.json</c> (WI-145 R34).</summary>
public static class ValidationLines
{
    public static IEnumerable<string> Of(ValidationView validation)
    {
        yield return validation.Passed switch
        {
            true => "Build & Test passed.",
            false => $"Build & Test failed: {validation.Reason}",
            null => "Build & Test is running.",
        };
        yield return $"Commit {Short(validation.Head)} merged with {validation.BaseBranch} {Short(validation.BaseCommit)}.";
        if (validation.Commands.Count > 0)
        {
            yield return "The agent chose these commands. DevCraft ran them and recorded the results.";
        }

        foreach (ValidationCommandView command in validation.Commands)
        {
            string result = command.Status switch
            {
                "exited" => $"exit code {command.ExitCode}",
                "timedOut" => "timed out",
                _ => command.Status,
            };
            yield return $"{command.Kind}: {command.Command}: {result}, {command.DurationSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s";
            yield return command.LogAvailable ? $"Log: {command.LogPath}" : "Log: removed";
        }

        if (validation.TestsPassed is not null || validation.TestsFailed is not null)
        {
            yield return $"Tests reported by the agent: {validation.TestsPassed?.ToString(CultureInfo.InvariantCulture) ?? "?"} passed, {validation.TestsFailed?.ToString(CultureInfo.InvariantCulture) ?? "?"} failed. DevCraft did not check these counts.";
        }
    }

    private static string Short(string commit) => commit.Length > 7 ? commit[..7] : commit;
}
