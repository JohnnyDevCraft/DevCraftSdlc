using System.Text.RegularExpressions;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

public sealed record AgentScanResult(IReadOnlyList<string> Found, IReadOnlyList<string> Missing);

/// <summary>
/// Finds installed agent systems and their models and thinking levels (AG-8, AG-9, research R-7). Neither tool has a
/// "list models" command, so the scanner parses <c>--help</c> and falls back to a known list. A rescan never deletes a
/// row; models and levels that disappear are marked inactive, and rows the operator added are left alone (OQ-21).
/// </summary>
public sealed partial class AgentSystemScanner(DevCraftDbContext db, IShellRunner shell)
{
    public sealed record KnownSystem(
        string Name,
        string Executable,
        string Arguments,
        string InteractiveArguments,
        string ModelArg,
        string ThinkingLevelArg,
        string[] Models,
        string[] ThinkingLevels);

    public static readonly KnownSystem[] KnownSystems =
    [
        new("Claude Code", "claude", "-p --dangerously-skip-permissions", "--dangerously-skip-permissions", "--model", "--effort",
            ["fable", "opus", "sonnet", "haiku"], ["low", "medium", "high", "xhigh", "max"]),
        new("Codex", "codex", "exec --dangerously-bypass-approvals-and-sandbox --skip-git-repo-check -", "--dangerously-bypass-approvals-and-sandbox", "-m", "-c model_reasoning_effort={value}",
            ["gpt-5-codex", "gpt-5"], ["minimal", "low", "medium", "high"]),
    ];

    public async Task<AgentScanResult> ScanAsync(string workingDirectory, CancellationToken cancellationToken = default)
    {
        var found = new List<string>();
        var missing = new List<string>();
        foreach (var known in KnownSystems)
        {
            var locate = await RunAsync(OperatingSystem.IsWindows()
                ? $"(Get-Command {known.Executable} -ErrorAction Stop).Source"
                : $"command -v {known.Executable}", workingDirectory, cancellationToken);
            var existing = db.AgentSystems.FirstOrDefault(s => s.Executable == known.Executable);
            if (locate.ExitCode != 0 || string.IsNullOrWhiteSpace(locate.Output))
            {
                missing.Add(known.Name);
                if (existing is not null)
                {
                    existing.Active = false;
                }

                continue;
            }

            var version = await RunAsync($"{known.Executable} --version", workingDirectory, cancellationToken);
            var help = await RunAsync($"{known.Executable} --help", workingDirectory, cancellationToken);
            var helpText = help.Output + "\n" + help.Error;
            var (models, levels) = ParseHelp(helpText);
            if (models.Count == 0)
            {
                models = [.. known.Models];
            }

            // Fallback levels only when the help is unreadable or still advertises the thinking-level option; an older
            // CLI without it must not be sent that flag (R10.1(e)).
            if (levels.Count == 0 && (string.IsNullOrWhiteSpace(helpText) || Advertises(helpText, known.ThinkingLevelArg)))
            {
                levels = [.. known.ThinkingLevels];
            }

            var system = existing ?? new AgentSystem
            {
                Name = known.Name,
                Executable = known.Executable,
                Arguments = known.Arguments,
                InteractiveArguments = known.InteractiveArguments,
                ModelArg = known.ModelArg,
                ThinkingLevelArg = known.ThinkingLevelArg,
            };
            if (existing is null)
            {
                db.AgentSystems.Add(system);
            }
            else if (string.IsNullOrWhiteSpace(existing.InteractiveArguments))
            {
                existing.InteractiveArguments = known.InteractiveArguments;
            }

            system.Active = true;
            system.ResolvedPath = FirstLine(locate.Output);
            system.Version = FirstLine(version.Output);
            Sync(system, models, levels);
            found.Add(known.Name);
        }

        db.SaveChanges();
        return new AgentScanResult(found, missing);
    }

    /// <summary>True when the help text mentions the dedicated option a thinking-level argument starts with.</summary>
    private static bool Advertises(string help, string argumentTemplate)
    {
        // A config override such as Codex's `-c key={value}` is not listed as its own option; trust it.
        if (argumentTemplate.Contains("{value}", StringComparison.Ordinal))
        {
            return true;
        }

        var option = argumentTemplate.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return option is not null && System.Text.RegularExpressions.Regex.IsMatch(help, $@"(^|[\s,]){System.Text.RegularExpressions.Regex.Escape(option)}([\s,=<]|$)", System.Text.RegularExpressions.RegexOptions.Multiline);
    }

    /// <summary>Reads thinking levels from a parenthesised list after <c>--effort</c>, and quoted model aliases after <c>--model</c>.</summary>
    public static (List<string> Models, List<string> Levels) ParseHelp(string help)
    {
        var levels = new List<string>();
        var effort = EffortPattern().Match(help);
        if (effort.Success)
        {
            levels = effort.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => ValuePattern().IsMatch(v)).ToList();
        }

        var models = new List<string>();
        var model = ModelPattern().Match(help);
        if (model.Success)
        {
            models = QuotedPattern().Matches(model.Groups[1].Value).Select(m => m.Groups[1].Value).Distinct().ToList();
        }

        return (models, levels);
    }

    private void Sync(AgentSystem system, List<string> models, List<string> levels)
    {
        var existingModels = system.Id == Guid.Empty ? [] : db.AgentSystemModels.Where(m => m.AgentSystemId == system.Id).ToList();
        foreach (var value in models)
        {
            var row = existingModels.FirstOrDefault(m => m.Value == value);
            if (row is null)
            {
                db.AgentSystemModels.Add(new AgentSystemModel { Name = value, Value = value, AgentSystem = system });
            }
            else
            {
                row.Active = true;
            }
        }

        foreach (var row in existingModels.Where(m => !m.AddedByOperator && !models.Contains(m.Value)))
        {
            row.Active = false;
        }

        var existingLevels = system.Id == Guid.Empty ? [] : db.AgentThinkingLevels.Where(t => t.AgentSystemId == system.Id).ToList();
        foreach (var value in levels)
        {
            var row = existingLevels.FirstOrDefault(t => t.Value == value);
            if (row is null)
            {
                db.AgentThinkingLevels.Add(new AgentThinkingLevel { Name = value, Value = value, AgentSystem = system });
            }
            else
            {
                row.Active = true;
            }
        }

        foreach (var row in existingLevels.Where(t => !t.AddedByOperator && !levels.Contains(t.Value)))
        {
            row.Active = false;
        }
    }

    private async Task<ShellResult> RunAsync(string command, string workingDirectory, CancellationToken cancellationToken)
    {
        try
        {
            return await shell.RunAsync(command, workingDirectory, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new ShellResult(-1, "", exception.Message);
        }
    }

    private static string? FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    [GeneratedRegex(@"--effort\b[^(]*?\(([^)]*)\)", RegexOptions.Singleline)]
    private static partial Regex EffortPattern();

    [GeneratedRegex(@"--model\b(.{0,400})", RegexOptions.Singleline)]
    private static partial Regex ModelPattern();

    [GeneratedRegex(@"'([a-z0-9][a-z0-9.\-]*)'")]
    private static partial Regex QuotedPattern();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.\-]*$")]
    private static partial Regex ValuePattern();
}
