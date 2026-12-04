using System.ComponentModel;
using System.Text.Json;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Runs a document agent without a conversation (commit message, constitution import, Infer Project Details): prompt
/// on stdin, JSON reply (Beta 12 TASK-017). Invalid JSON is an error and nothing is written. In a Git repository the
/// working tree is compared before and after, and any change is reported as a warning. The prompt sits in a private
/// per-run temp folder, and a run that outlasts <see cref="DefaultTimeout"/> (or is cancelled) is stopped, its whole
/// process tree killed, and reported as an error.
/// </summary>
public sealed class HeadlessAgentRunner(IShellRunner shell, IGitRunner git, TimeSpan? timeout = null)
{
    public const string JsonOnlyRule = "Return JSON only; do not create or modify files.";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(15);

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;

    public HeadlessAgentResult Run(AgentChoice choice, string prompt, string workingDirectory, CancellationToken cancellationToken = default)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("devcraft-");
        try
        {
            string promptFile = Path.Combine(folder.FullName, "prompt.md");
            File.WriteAllText(promptFile, $"{prompt.TrimEnd()}\n\n{JsonOnlyRule}\n");
            bool repository = IsRepository(workingDirectory);
            string? headBefore = repository ? git.Run(workingDirectory, ["rev-parse", "HEAD"]).StandardOutput.Trim() : null;
            HashSet<string> before = repository ? Porcelain(workingDirectory) : [];
            string command = AgentCommandBuilder.Build(choice.System, choice.Model, choice.ThinkingLevel, promptFile, shell, OperatingSystem.IsWindows());
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(_timeout);
            ShellResult result;
            try
            {
                result = shell.RunAsync(command, workingDirectory, limit.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                string why = cancellationToken.IsCancellationRequested
                    ? $"{choice.System.Name} was cancelled and stopped. Nothing was written."
                    : $"{choice.System.Name} did not finish within {_timeout.TotalMinutes:0.##} minutes and was stopped. Nothing was written.";
                return new HeadlessAgentResult(false, null, why, repository ? Changed(workingDirectory, before, headBefore) : []);
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                return new HeadlessAgentResult(false, null, $"Could not start {choice.System.Name}: {exception.Message} Nothing was written.", []);
            }

            List<string> changed = repository ? Changed(workingDirectory, before, headBefore) : [];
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
            folder.Delete(recursive: true);
        }
    }

    /// <summary>Without git (not installed) there is nothing to compare, so the run goes ahead without the check.</summary>
    private bool IsRepository(string workingDirectory)
    {
        try
        {
            return git.Run(workingDirectory, ["rev-parse", "--is-inside-work-tree"]).StandardOutput.Trim() == "true";
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private List<string> Changed(string workingDirectory, HashSet<string> before, string? headBefore)
    {
        List<string> changed = Porcelain(workingDirectory).Except(before).Order(StringComparer.Ordinal).ToList();
        string headAfter = git.Run(workingDirectory, ["rev-parse", "HEAD"]).StandardOutput.Trim();
        if (headBefore is { Length: > 0 } && headAfter.Length > 0 && headAfter != headBefore)
        {
            changed.Insert(0, $"HEAD moved from {headBefore} to {headAfter}");
        }

        return changed;
    }

    private HashSet<string> Porcelain(string workingDirectory) =>
        git.Run(workingDirectory, ["status", "--porcelain"]).StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .Select(line => line.Length > 3 ? line[3..].Trim() : "")
            .Where(path => path.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
}
