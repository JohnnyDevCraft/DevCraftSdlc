using System.Text.RegularExpressions;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Board;
using DevCraft.Cli.Library;

namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>
/// TEST-068 (R9.2, TASK-097): every top-level command in <c>DevCraftCli.cs</c>, every Spec C2 row and every menu still
/// left in the legacy <c>DevCraftMenuCommand.cs</c> has a disposition in <c>docs/parity-inventory.md</c>, and each
/// superseded command prints the redirect message the table quotes and exits 0.
/// </summary>
public sealed partial class DispositionTests
{
    private static readonly string[] Dispositions = ["Kept", "Adapted", "Kept, adapted", "Superseded", "Removed"];

    /// <summary>The existing features and menus Clarification C2 names (Spec "Handling of existing CLI-only features").</summary>
    private static readonly string[] SpecC2Items =
    [
        "Features menu", "`devcraft feature new`", "Feature storage selection", "legacy feature index",
        "Commit Code", "Switch and Pull", "Create Branch", "Merge From",
        "Start a feature conversation", "open feature directory",
        "Project Management actions", "Remove Working Copy",
        "Edit Soul", "Create Skill, Standard, Architecture, Project Type",
        "Git tooling, supported clients, situation setup",
        "`devcraft list", "`devcraft merge`", "`devcraft select-agent`", "`devcraft -force`",
        "Logging menu", "Situational Conversation menu", "Skills menu", "Configure DevCraft menu",
    ];

    /// <summary>How to run each superseded command without a service. A new superseded command must be added here.</summary>
    private static readonly Dictionary<string, Func<TextWriter, int>> SupersededCommands = new(StringComparer.Ordinal)
    {
        ["`devcraft feature new`"] = output => FeatureCliCommand.Run(["new"], new FakeApi { Down = true }.Client, output, TextWriter.Null),
        ["`devcraft merge`"] = MergeCommand.Run,
        ["`devcraft select-agent`"] = SelectAgentCommand.Run,
    };

    private static readonly string[] LegacyMenuNavigation = ["Back", "Edit", "Exit"];

    [Fact]
    public void EveryLegacyCommandRecorded()
    {
        var rows = ParityInventoryDocument.DispositionRows(ParityInventoryDocument.Read());
        List<string> problems = [];

        problems.AddRange(rows
            .Where(row => !Dispositions.Contains(row.Disposition))
            .Select(row => $"'{row.Existing}': unknown disposition '{row.Disposition}'"));
        problems.AddRange(rows
            .Where(row => row.Location.Length == 0)
            .Select(row => $"'{row.Existing}': no new location or message"));

        string cli = SourceTree.CSharp("DevCraft.Cli")["DevCraftCli.cs"];
        foreach (string command in TopLevelCommand().Matches(cli).Select(m => m.Groups[1].Value))
        {
            if (!rows.Any(row => row.Existing.Contains($"`devcraft {command}", StringComparison.Ordinal)))
            {
                problems.Add($"Top-level command '{command}' has no disposition row");
            }
        }

        string legacyMenu = SourceTree.CSharp("DevCraft.Cli")["DevCraftMenuCommand.cs"];
        foreach (string menu in MenuLabel().Matches(legacyMenu).Select(m => m.Groups[1].Value).Except(LegacyMenuNavigation))
        {
            if (!rows.Any(row => row.Existing.StartsWith($"{menu} menu", StringComparison.Ordinal)))
            {
                problems.Add($"Legacy menu '{menu}' in DevCraftMenuCommand.cs has no disposition row");
            }
        }

        problems.AddRange(SpecC2Items
            .Where(item => !rows.Any(row => row.Existing.Contains(item, StringComparison.Ordinal)))
            .Select(item => $"Spec C2 item '{item}' has no disposition row"));

        foreach (var row in rows.Where(r => r.Disposition == "Superseded" && r.Existing.StartsWith("`devcraft ", StringComparison.Ordinal)))
        {
            problems.AddRange(SupersededPrintsRedirect(row.Existing, row.Location));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static IEnumerable<string> SupersededPrintsRedirect(string command, string location)
    {
        if (!SupersededCommands.TryGetValue(command, out var run))
        {
            yield return $"Superseded {command} is not wired into DispositionTests";
            yield break;
        }

        Match quoted = PrintedMessage().Match(location);
        if (!quoted.Success)
        {
            yield return $"Superseded {command}: the table must say 'Prints \"...\" and exits 0'";
            yield break;
        }

        using StringWriter output = new();
        int exitCode = run(output);
        if (exitCode != 0)
        {
            yield return $"Superseded {command} exited {exitCode}";
        }

        if (!output.ToString().Contains(quoted.Groups[1].Value, StringComparison.Ordinal))
        {
            yield return $"Superseded {command} printed '{output.ToString().Trim()}', not '{quoted.Groups[1].Value}'";
        }
    }

    [GeneratedRegex(@"Is\(""([^""]+)""\)")]
    private static partial Regex TopLevelCommand();

    [GeneratedRegex(@"private const string \w+ = ""([^""]+)"";")]
    private static partial Regex MenuLabel();

    [GeneratedRegex(@"Prints ""([^""]+)"" and exits 0")]
    private static partial Regex PrintedMessage();
}
