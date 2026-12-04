using System.Text.RegularExpressions;
using DevCraft.Cli.Agents;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-040: agent choice comes from configured Agent Systems; the profile's supported clients are not read (TASK-061).</summary>
public sealed class HandoffUsesConfiguredSystemsTests
{
    private static readonly string[] NewMenuFolders = ["Agents", "Assist", "Library", "Menus", "Navigation", "Scope"];

    private static readonly string[] LegacyClientNames =
        ["SupportedClients", "SupportedTerminalClient", "DefaultTerminalClient", "TerminalScanRunner", "ProfileConfigurationReader", "AgentSelectionCommand"];

    [Fact]
    public void NoSupportedClientReadAtRuntime()
    {
        var cli = Path.Combine(RepositoryRoot(), "src", "DevCraft.Cli");
        var offenders = NewMenuFolders
            .Select(folder => Path.Combine(cli, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .SelectMany(file => LegacyClientNames.Where(name => File.ReadAllText(file).Contains(name, StringComparison.Ordinal)).Select(name => $"{Path.GetFileName(file)}: {name}"))
            .ToList();

        Assert.Empty(offenders);
        Assert.DoesNotContain("AgentSelectionCommand", Method(Path.Combine(cli, "ProcessCliHost.cs"), "RunSelectAgent"));
    }

    [Fact]
    public void SelectAgentCommandRedirects()
    {
        using var output = new StringWriter();

        var exit = SelectAgentCommand.Run(output);

        Assert.Equal(0, exit);
        Assert.Equal("Configure agents under Agents > Agent Systems", output.ToString().Trim());
    }

    [Fact]
    public void ProcessHostSelectAgentPrintsTheRedirect()
    {
        var original = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);
        int exit;
        try
        {
            exit = new ProcessCliHost().RunSelectAgent();
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.Equal(0, exit);
        Assert.Contains(SelectAgentCommand.Message, output.ToString(), StringComparison.Ordinal);
    }

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("DevCraft.slnx not found above the test output.");
    }

    /// <summary>The text of a one-method body, from its signature to the next public member.</summary>
    internal static string Method(string file, string name)
    {
        var text = File.ReadAllText(file);
        var match = Regex.Match(text, $@"public int {name}\(.*?(?=\n    public )", RegexOptions.Singleline);
        Assert.True(match.Success, $"{name} not found in {file}");
        return match.Value;
    }
}
