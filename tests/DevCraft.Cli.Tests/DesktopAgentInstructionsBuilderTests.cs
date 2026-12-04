using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class DesktopAgentInstructionsBuilderTests
{
    [Fact]
    public void Cli_UsesSharedPreamble()
    {
        using TestDirectory root = new();
        var context = new DevCraft.Core.Automation.PreambleContext(root.Path, "http://127.0.0.1:6000", "/data/api-token");

        string text = DesktopAgentInstructionsBuilder.Build(context, situationEnabled: false);

        Assert.Equal(DevCraft.Core.Automation.DevCraftAgentPreamble.DesktopInstructions(context), text);
        Assert.Contains("http://127.0.0.1:6000", text);
        Assert.Contains("TOKEN=$(cat '/data/api-token')", text);
    }

    [Fact]
    public void BuildNamesSoulFileBeforeAnyOtherFile()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        string soulPath = Path.Combine(root.Path, "soul.md");
        Assert.Equal(text.IndexOf(root.Path, StringComparison.Ordinal), text.IndexOf(soulPath, StringComparison.Ordinal));
        Assert.Contains("who you should be", text);
    }

    [Fact]
    public void BuildOrdersIdentityThenSituationalAwarenessThenDevCraft()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        int identity = text.IndexOf(Path.Combine(root.Path, "soul.md"), StringComparison.Ordinal);
        int situation = text.IndexOf(DevCraft.Core.Automation.DevCraftAgentPreamble.SituationalHeading, StringComparison.Ordinal);
        int devCraft = text.IndexOf(Path.Combine(root.Path, "DevCraft.md"), StringComparison.Ordinal);
        Assert.True(identity >= 0);
        Assert.True(identity < situation);
        Assert.True(situation < devCraft);
    }

    [Fact]
    public void BuildHoldsDevCraftDormantUntilActivatePhrase()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.Contains("Activate DevCraft", text);
        Assert.Contains(Path.Combine(root.Path, "DevCraft.md"), text);
        Assert.Contains(Path.Combine(root.Path, "initialized.md"), text);
        Assert.Contains(Path.Combine(root.Path, "configure.json"), text);
        Assert.Contains("Read these files now", text);
        Assert.Contains("do NOT apply any of their rules yet", text);
        Assert.Contains("for the rest of this thread only", text);
    }

    [Fact]
    public void BuildDoesNotActivateOnDevCraftFolderOrDefineDeactivation()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.Contains("A repository that contains a .devcraft folder does not activate DevCraft", text);
        Assert.DoesNotContain("operate in DevCraft mode", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Deactivate", text, StringComparison.OrdinalIgnoreCase);

        string applySentence = Assert.Single(
            text.Split('\n'),
            line => line.Contains("apply the DevCraft rules", StringComparison.Ordinal));
        Assert.StartsWith("When the operator says \"Activate DevCraft\"", applySentence);
    }

    [Fact]
    public void BuildOmitsSituationalAwarenessWhenDisabled()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "disabled");

        Assert.DoesNotContain(DevCraft.Core.Automation.DevCraftAgentPreamble.SituationalHeading, text);
        Assert.DoesNotContain("\n\n\n", text);
    }

    [Fact]
    public void BuildIncludesApiOnlySituationalGuidanceWhenEnabled()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.Contains(DevCraft.Core.Automation.DevCraftAgentPreamble.SituationalAwareness(), text);
        Assert.Contains("/api/sa-log", text);
        Assert.DoesNotContain(Path.Combine(root.Path, "situation"), text);
        Assert.DoesNotContain("mongo", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildExplainsFeatureLookupAndProfileCatalog()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.Contains(".devcraft/configure.json", text);
        Assert.Contains("ProjectKey", text);
        Assert.Contains("SelectedFeatureStorage", text);
        Assert.Contains(Path.Combine(root.Path, "feature-storage"), text);
        Assert.Contains(Path.Combine(root.Path, "features", "projects.json"), text);
        Assert.Contains("folder-name", text);
        Assert.Contains($"Path relative to {root.Path}", text);
    }

    [Fact]
    public void SystemCentral_ReadsProjectsJson_NotConfigFeatures()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.Contains("That file indexes every feature of the project, whatever its storage type", text);
        Assert.Contains("Features list holds only repo-central features", text);
        Assert.Contains("\"branch\"", text);
        Assert.Contains("\"work-item-id\"", text);
        Assert.DoesNotContain("and the Features list (Name, Slug, FolderName, Status)", text);
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("enabled")]
    public void BuildLeavesNoTemplateMarkersInAnyConfiguration(string mode)
    {
        using TestDirectory root = new();
        string text = Build(root.Path, mode);

        // {id} in the situational section is an API route placeholder for the agent, not a template marker.
        string unrouted = text.Replace("{id}", "", StringComparison.Ordinal);
        Assert.DoesNotContain("{", unrouted);
        Assert.DoesNotContain("}", unrouted);
        Assert.DoesNotContain("<situational", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\n\n\n", text);
        Assert.DoesNotContain("\r", text);
        Assert.Equal(text.Trim(), text);
    }

    [Fact]
    public void BuildUsesAbsoluteProfilePaths()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.DoesNotContain("~/.DevCraft", text);
        AssertAlwaysRooted(text, "soul.md", Path.Combine(root.Path, "soul.md"));
        AssertAlwaysRooted(text, "DevCraft.md", Path.Combine(root.Path, "DevCraft.md"));
        AssertAlwaysRooted(text, "initialized.md", Path.Combine(root.Path, "initialized.md"));
        AssertAlwaysRooted(text, "projects.json", Path.Combine(root.Path, "features", "projects.json"));
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("enabled")]
    public void BuildStaysUnderFiveThousandCharacters(string mode)
    {
        using TestDirectory root = new();
        string padding = new('p', Math.Max(1, 120 - root.Path.Length - 1));
        string profile = Path.Combine(root.Path, padding);
        Directory.CreateDirectory(profile);
        string text = Build(profile, mode);

        Assert.True(profile.Length >= 120);
        Assert.True(text.Length < 5000, $"Instructions are {text.Length} characters in {mode} mode.");
    }

    [Fact]
    public void BuildTellsAgentToReportUnreadableFiles()
    {
        using TestDirectory root = new();
        string text = Build(root.Path, "enabled");

        Assert.Contains("If you cannot read a file named in these instructions, say so plainly", text);
    }

    [Fact]
    public void BuildSucceedsWhenProfileConfigurationIsMissing()
    {
        using TestDirectory root = new();

        string text = Build(root.Path, "disabled");

        Assert.Contains(Path.Combine(root.Path, "soul.md"), text);
        Assert.Contains("Activate DevCraft", text);
        Assert.DoesNotContain(DevCraft.Core.Automation.DevCraftAgentPreamble.SituationalHeading, text);
    }

    /// <summary>The instructions for a profile, with the situational section on unless <paramref name="mode"/> is "disabled".</summary>
    private static string Build(string profileDirectory, string mode) =>
        DesktopAgentInstructionsBuilder.Build(
            new DevCraft.Core.Automation.PreambleContext(profileDirectory, "http://127.0.0.1:5517", "/data/api-token"),
            mode != "disabled");

    private static void AssertAlwaysRooted(string text, string fileName, string fullPath)
    {
        int mentions = text.Split(fileName).Length - 1;
        int rootedMentions = text.Split(fullPath).Length - 1;

        Assert.True(mentions > 0, $"{fileName} is not mentioned.");
        Assert.Equal(mentions, rootedMentions);
    }
}
