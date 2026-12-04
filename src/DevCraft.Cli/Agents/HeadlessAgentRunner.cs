using System.Text.Json;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Runs a document agent without a conversation (commit message, constitution import, Infer Project Details): prompt
/// on stdin, JSON reply (Beta 12 TASK-017). Invalid JSON is an error and nothing is written. In a Git repository the
/// working tree is compared before and after, and any change is reported as a warning.
/// </summary>
public sealed class HeadlessAgentRunner(IShellRunner shell, IGitRunner git)
{
    public const string JsonOnlyRule = "Return JSON only; do not create or modify files.";

    public HeadlessAgentResult Run(AgentChoice choice, string prompt, string workingDirectory, CancellationToken cancellationToken = default)
    {
        string promptFile = Path.Combine(Path.GetTempPath(), $"devcraft-headless-{Guid.NewGuid():N}.md");
        File.WriteAllText(promptFile, $"{prompt.TrimEnd()}\n\n{JsonOnlyRule}\n");
        bool repository = git.Run(workingDirectory, ["rev-parse", "--is-inside-work-tree"]).StandardOutput.Trim() == "true";
        string? headBefore = repository ? git.Run(workingDirectory, ["rev-parse", "HEAD"]).StandardOutput.Trim() : null;
        HashSet<string> before = repository ? Porcelain(workingDirectory) : [];
        try
        {
            string command = AgentCommandBuilder.Build(choice.System, choice.Model, choice.ThinkingLevel, promptFile, shell, OperatingSystem.IsWindows());
            ShellResult result = shell.RunAsync(command, workingDirectory, cancellationToken).GetAwaiter().GetResult();
            List<string> changed = [];
            if (repository)
            {
                changed = Porcelain(workingDirectory).Except(before).Order(StringComparer.Ordinal).ToList();
                string headAfter = git.Run(workingDirectory, ["rev-parse", "HEAD"]).StandardOutput.Trim();
                if (headBefore is { Length: > 0 } && headAfter.Length > 0 && headAfter != headBefore)
                {
                    changed.Insert(0, $"HEAD moved from {headBefore} to {headAfter}");
                }
            }

            if (result.ExitCode != 0)
            {
                return new HeadlessAgentResult(false, null, $"{choice.System.Name} exited with code {result.ExitCode}: {result.Error.Trim()}", changed);
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(JsonPayloadExtractor.Extract(result.Output));
                return new HeadlessAgentResult(true, document.RootElement.Clone(), null, changed);
            }
            catch (JsonException exception)
            {
                return new HeadlessAgentResult(false, null, $"{choice.System.Name} did not return valid JSON ({exception.Message}). Nothing was written.", changed);
            }
        }
        finally
        {
            File.Delete(promptFile);
        }
    }

    private HashSet<string> Porcelain(string workingDirectory) =>
        git.Run(workingDirectory, ["status", "--porcelain"]).StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .Select(line => line.Length > 3 ? line[3..].Trim() : "")
            .Where(path => path.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
}
