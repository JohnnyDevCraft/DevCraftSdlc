using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class DevCraftMenuCommandTests : IDisposable
{
    private static readonly ProjectProfile SampleProfile = new(
        "Sample Project",
        "Validate menu behavior.",
        "A sample project for menu command tests.");

    public DevCraftMenuCommandTests()
    {
        DevCraftMenuCommand.CommandExists = command => command == "codex";
    }

    public void Dispose()
    {
        DevCraftMenuCommand.CommandExists = CommandLocator.Exists;
    }

    [Fact]
    public void RunMainMenuNoLongerShowsProjectManagement()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        IReadOnlyList<string> mainChoices = console.SelectChoices[0];
        Assert.DoesNotContain("Project Management", mainChoices);
        Assert.DoesNotContain("Project discovery", mainChoices);
        Assert.DoesNotContain("Project design", mainChoices);
        Assert.DoesNotContain("Project theme", mainChoices);
        Assert.DoesNotContain("Project setup", mainChoices);
        Assert.DoesNotContain("Create Project", mainChoices);
    }

    [Fact]
    public void RunNewFeatureCancelledStartingPromptCreatesNoFeature()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        FakeConsoleInteraction console = new([], ["Features", "New feature", "Exit"]);
        console.EnqueueFieldEdit(NewFeatureForm("Cancelled Feature"));
        console.EnqueueTextEdit("Discarded", saved: false);
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), featureLauncher);

        Assert.Empty(featureLauncher.Launches);
        Assert.Empty(ProjectDevCraftConfigurationReader.Read(root.Path)!.Features);
        Assert.DoesNotContain("Which AI client should I use?", console.SelectTitles);
    }

    private static Dictionary<string, string> NewFeatureForm(string name, string workItemId = "", string workItemUrl = "", string workItemTitle = "")
    {
        return new Dictionary<string, string>
        {
            ["FeatureName"] = name,
            ["WorkItemId"] = workItemId,
            ["WorkItemTitle"] = workItemTitle,
            ["WorkItemUrl"] = workItemUrl,
        };
    }

    private static StartupContext MenuContext(TestDirectory root, TestDirectory profileRoot)
    {
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProfileStructureInitializer.Ensure(profile);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);

        return new StartupContext(root.Path, profile, Path.Combine(profile, "soul.md"));
    }

    [Fact]
    public void RunOnlyShowsAvailableAiClients()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProfileStructureInitializer.Ensure(profile);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        // Skills is the last legacy entry that launches through the AI client picker (Beta 12 removed Project
        // Management in TASK-056 and Situational Conversation in TASK-086).
        FakeConsoleInteraction console = new([], ["Skills", "Create Skill (create-skill)", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        int clientPromptIndex = console.SelectTitles.FindIndex(title => title == "Which AI client should I use?");
        IReadOnlyList<string> choices = console.SelectChoices[clientPromptIndex];
        string choice = Assert.Single(choices);
        Assert.Equal("OpenAI Codex (codex)", choice);
    }

    [Fact]
    public void RunReturnsToMenuWhenAiClientFailsToStart()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProfileStructureInitializer.Ensure(profile);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        // Skills is the last legacy entry that launches through the AI client picker (Beta 12 removed Project
        // Management in TASK-056 and Situational Conversation in TASK-086).
        FakeConsoleInteraction console = new([], ["Skills", "Create Skill (create-skill)", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new()
        {
            ExceptionToThrow = new InvalidOperationException("Could not start OpenAI Codex."),
        };
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        Assert.Contains(
            console.SelectTitles,
            title => title.Contains("Could not start the selected AI client", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RunSkillsMenuLaunchesSelectedSkill()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        using TestDirectory sourceRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProfileStructureInitializer.Ensure(profile, sourceRoot.Path);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Skills", "Create Skill (create-skill)", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        string instruction = Assert.Single(launcher.Instructions);
        Assert.Contains("Use the selected DevCraft skill", instruction);
        Assert.Contains("Create Skill", instruction);
        Assert.Contains("create-skill", instruction);
        Assert.Contains(Path.Combine(profile, "skills", "Create-Skill.md"), instruction);
        Assert.Contains("ask the user for the details required by that skill", instruction);
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunSkillsMenuBackReturnsToMainMenu()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        using TestDirectory sourceRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProfileStructureInitializer.Ensure(profile, sourceRoot.Path);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Skills", "Back", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        Assert.Contains("Select a skill", console.SelectTitles);
        int skillIndex = console.SelectTitles.FindIndex(title => title == "Select a skill");
        Assert.Contains("Back", console.SelectChoices[skillIndex]);
        Assert.Empty(launcher.Instructions);
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunWithoutRepositoryConfigurationSaysWhyItStops()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        FakeConsoleInteraction console = new([]);

        DevCraftMenuCommand.Run(new StartupContext(root.Path, profile, Path.Combine(profile, "soul.md")), console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.Contains(console.StatusMessages, message => message.Contains(".devcraft/configure.json is missing", StringComparison.Ordinal));
    }

    [Fact]
    public void RunWithUnreadableRepositoryConfigurationSaysWhyItStops()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(ProjectDevCraftConfigurationStore.PathFor(root.Path), "{ not json");
        FakeConsoleInteraction console = new([]);

        DevCraftMenuCommand.Run(new StartupContext(root.Path, profile, Path.Combine(profile, "soul.md")), console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.Contains(console.StatusMessages, message => message.Contains(".devcraft/configure.json is not valid JSON", StringComparison.Ordinal));
    }

}
