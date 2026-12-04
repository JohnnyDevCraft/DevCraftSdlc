using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// TEST-073 for Package 4's folders: create and edit inputs use Terminal.Gui forms, so <c>Ask(</c> appears only at the
/// allowed single free-text prompts with no default (here: the Create Project target folder) (TASK-106, AN-20).
/// </summary>
public sealed class RepoProjectFormsNoAskTests
{
    private static readonly string[] Allowed = ["Projects/CreateProjectFlow.cs: Folder to create the project in"];

    private static string CliSource([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "src", "DevCraft.Cli"));

    [Fact]
    public void NoSpectreAskForEdits()
    {
        string root = CliSource();
        List<string> found = [];
        foreach (string folder in new[] { "Projects", "RepoGroups" })
        {
            foreach (string file in Directory.GetFiles(Path.Combine(root, folder), "*.cs"))
            {
                foreach (Match match in Regex.Matches(File.ReadAllText(file), @"\.Ask\(\s*""([^""]*)"""))
                {
                    found.Add($"{folder}/{Path.GetFileName(file)}: {match.Groups[1].Value}");
                }
            }
        }

        Assert.Equal(Allowed, found.Order().ToArray());
    }
}
