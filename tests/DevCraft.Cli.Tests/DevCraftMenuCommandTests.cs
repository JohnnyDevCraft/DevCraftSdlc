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
    public void RunLaunchesProjectDiscovery()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Project Management", "Project discovery", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        string instruction = Assert.Single(launcher.Instructions);
        Assert.Contains("project discovery", instruction, StringComparison.OrdinalIgnoreCase);
        Assert.True(console.MenuShellCount > 0);
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunProjectDiscoveryAsksStartingPromptBeforeClientAndPassesIt()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        FakeConsoleInteraction console = new([], ["Project Management", "Project discovery", "OpenAI Codex (codex)", "Exit"]);
        console.EnqueueTextEdit("Let's define the MVP.");
        FakeDevCraftAiSessionLauncher launcher = new();

        DevCraftMenuCommand.Run(context, console, launcher, new FakeFeatureAiSessionLauncher());

        int promptIndex = console.Events.IndexOf("text:Starting Prompt");
        int clientIndex = console.Events.IndexOf("select:Which AI client should I use?");
        Assert.True(promptIndex >= 0);
        Assert.True(clientIndex > promptIndex);
        Assert.Equal("Let's define the MVP.", Assert.Single(launcher.StartingPrompts));
    }

    [Fact]
    public void RunProjectDiscoveryCancelledStartingPromptReturnsToMenuWithoutLaunching()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        FakeConsoleInteraction console = new([], ["Project Management", "Project discovery", "Exit"]);
        console.EnqueueTextEdit("Discarded", saved: false);
        FakeDevCraftAiSessionLauncher launcher = new();

        DevCraftMenuCommand.Run(context, console, launcher, new FakeFeatureAiSessionLauncher());

        Assert.Empty(launcher.Launches);
        Assert.DoesNotContain("Which AI client should I use?", console.SelectTitles);
        Assert.Contains(console.SelectTitles, title => title.StartsWith("Agent handoff cancelled.", StringComparison.Ordinal));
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

    [Fact]
    public void RunImportSpecKitConstitutionWithoutConstitutionDoesNotCallAgent()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        FakeConsoleInteraction console = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);
        FakeRepositoryDocumentAgent agent = new();

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);

        Assert.Empty(agent.Prompts);
        Assert.StartsWith("No SpecKit constitution found at .specify/memory/constitution.md.", console.SelectTitles.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public void RunImportSpecKitConstitutionRunsDefaultAgentHeadlessAndWritesChangedFiles()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        File.WriteAllText(context.SoulFilePath, "- Default terminal AI agent: Claude AI\n");
        FakeConsoleInteraction console = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);
        FakeRepositoryDocumentAgent agent = new()
        {
            Response = """{"success":true,"summary":"Added principles.","files":[{"name":"GOV.md","content":"# GOV.md\n\nPrinciple I\n"},{"name":"src/App.cs","content":"x"}]}""",
        };

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);

        Assert.Equal("claude-code", Assert.Single(agent.Clients).Slug);
        Assert.Contains(Path.Combine(root.Path, ".specify", "memory", "constitution.md"), Assert.Single(agent.Prompts));
        Assert.Contains("Reading the SpecKit constitution with Claude Code...", console.StatusMessages);
        Assert.DoesNotContain("Which AI client should I use?", console.SelectTitles);
        Assert.DoesNotContain("Starting Prompt", console.TextEditTitles);
        Assert.Equal("# GOV.md\n\nPrinciple I\n", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "GOV.md")));
        Assert.False(File.Exists(Path.Combine(root.Path, ".devcraft", "src", "App.cs")));
        string notice = console.SelectTitles.Last();
        Assert.Contains("Updated GOV.md.", notice);
        Assert.Contains("src/App.cs", notice);
        Assert.Contains("Added principles.", notice);
    }

    [Fact]
    public void RunImportSpecKitConstitutionTwiceReportsNoChangesWhenFilesMatch()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        FakeConsoleInteraction console = new([], ["Project Management", "Import SpecKit Constitution", "Project Management", "Import SpecKit Constitution", "Yes", "Exit"]);
        FakeRepositoryDocumentAgent agent = new()
        {
            Response = """{"success":true,"summary":"","files":[{"name":"GOV.md","content":"# GOV.md\n"}]}""",
        };

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);

        Assert.Equal(2, agent.Prompts.Count);
        Assert.Contains("No DevCraft files changed", console.SelectTitles.Last());
    }

    [Fact]
    public void RunImportSpecKitConstitutionReportsAgentFailureWithoutWriting()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        FakeConsoleInteraction console = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);
        FakeRepositoryDocumentAgent agent = new() { Response = "I could not do it." };

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);

        Assert.StartsWith("SpecKit constitution import failed:", console.SelectTitles.Last(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root.Path, ".devcraft", "GOV.md")));
    }

    [Fact]
    public void RunInferProjectDetailsUsesSpecKitSourcesWhenPresentAndWritesAllowedFiles()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        Directory.CreateDirectory(Path.Combine(root.Path, "specs", "001-login"));
        FakeConsoleInteraction console = new([], ["Project Management", "Infer Project Details", "Exit"]);
        FakeRepositoryDocumentAgent agent = new()
        {
            Response = """{"success":true,"summary":"Inferred.","files":[{"name":"ARCH.md","content":"# ARCH.md\n"},{"name":"MODEL.md","content":"# MODEL.md\n"},{"name":"AGENT.md","content":"x"}]}""",
        };

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);

        string prompt = Assert.Single(agent.Prompts);
        Assert.Contains(Path.Combine(root.Path, "specs"), prompt);
        Assert.Contains(Path.Combine(root.Path, ".specify", "memory", "constitution.md"), prompt);
        Assert.Contains("Inferring project details with OpenAI Codex...", console.StatusMessages);
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "ARCH.md")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "MODEL.md")));
        Assert.False(File.Exists(Path.Combine(root.Path, ".devcraft", "AGENT.md")));
        Assert.Contains("Updated ARCH.md, MODEL.md.", console.SelectTitles.Last());
    }

    [Fact]
    public void RunImportSpecKitConstitutionRecordsConstitutionMd5InDevCraftReadme()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        string readmePath = Path.Combine(root.Path, ".devcraft", "README.md");
        File.WriteAllText(readmePath, "# README.md\n\n## Purpose\n\nKeep me.\n");
        FakeConsoleInteraction console = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: new FakeRepositoryDocumentAgent());

        string expectedHash = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(
            File.ReadAllBytes(Path.Combine(root.Path, ".specify", "memory", "constitution.md"))));
        string readme = File.ReadAllText(readmePath);
        Assert.Contains("Keep me.", readme);
        Assert.Contains("## SpecKit Constitution", readme);
        Assert.Contains("- File: `.specify/memory/constitution.md`", readme);
        Assert.Contains($"- MD5: `{expectedHash}`", readme);
        Assert.Contains("first import", console.SelectTitles.Last());
    }

    [Fact]
    public void RunImportSpecKitConstitutionDetectsChangedConstitutionAndReplacesRecordedHash()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        FakeConsoleInteraction first = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);
        FakeRepositoryDocumentAgent agent = new();
        DevCraftMenuCommand.Run(context, first, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);
        string readmePath = Path.Combine(root.Path, ".devcraft", "README.md");
        string firstReadme = File.ReadAllText(readmePath);

        FakeConsoleInteraction alreadyImported = new([], ["Project Management", "Import SpecKit Constitution", "No", "Exit"]);
        DevCraftMenuCommand.Run(context, alreadyImported, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);
        Assert.Single(agent.Prompts);
        Assert.Contains(alreadyImported.SelectTitles, title => title.Contains("already been imported", StringComparison.Ordinal));
        Assert.Equal(["No", "Yes"], alreadyImported.SelectChoices[2]);
        Assert.StartsWith("The SpecKit constitution is already imported", alreadyImported.SelectTitles.Last(), StringComparison.Ordinal);

        FakeConsoleInteraction forced = new([], ["Project Management", "Import SpecKit Constitution", "Yes", "Exit"]);
        DevCraftMenuCommand.Run(context, forced, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);
        Assert.Contains("unchanged since the last import", forced.SelectTitles.Last());
        Assert.Contains("unchanged since the last import", agent.Prompts[1]);
        Assert.Equal(firstReadme, File.ReadAllText(readmePath));

        File.AppendAllText(Path.Combine(root.Path, ".specify", "memory", "constitution.md"), "## Principle II\n");
        FakeConsoleInteraction changed = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);
        DevCraftMenuCommand.Run(context, changed, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: agent);

        Assert.Contains("changed since the last import", changed.SelectTitles.Last());
        Assert.Contains("has changed since the last import", agent.Prompts[2]);
        string readme = File.ReadAllText(readmePath);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(readme, "## SpecKit Constitution"));
        Assert.NotEqual(firstReadme, readme);
    }

    [Fact]
    public void RunImportSpecKitConstitutionFailureDoesNotRecordHash()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteConstitution(root.Path);
        FakeConsoleInteraction console = new([], ["Project Management", "Import SpecKit Constitution", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher(), documentAgent: new FakeRepositoryDocumentAgent { Response = "nope" });

        string readmePath = Path.Combine(root.Path, ".devcraft", "README.md");
        Assert.False(File.Exists(readmePath) && File.ReadAllText(readmePath).Contains("## SpecKit Constitution"));
    }

    private static void WriteConstitution(string repositoryPath)
    {
        string memory = Path.Combine(repositoryPath, ".specify", "memory");
        Directory.CreateDirectory(memory);
        File.WriteAllText(Path.Combine(memory, "constitution.md"), "# Constitution\n\n## Principle I\n");
    }

    [Fact]
    public void RemoveWorkingCopy_Confirm_Removes()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        string other = Path.Combine(root.Path, "Active Work 1", "ProjectCodeArc");
        Directory.CreateDirectory(other);
        WriteCopies(context, new WorkingCopy(other, "story/1", new DateTimeOffset(2026, 10, 15, 8, 30, 0, TimeSpan.Zero)), new WorkingCopy(root.Path, "main", null));
        string choice = $"Active Work 1 — {other} — story/1 — last seen 2026-10-15 08:30 UTC";
        FakeConsoleInteraction console = new([], ["Project Management", "Remove Working Copy", choice, "Yes", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.Contains(choice, console.SelectChoices[console.SelectTitles.IndexOf("Remove Working Copy")]);
        Assert.Contains($"Remove working copy {other}?", console.SelectTitles);
        Assert.Equal([root.Path], CopyPaths(context));
        Assert.StartsWith($"Removed working copy Active Work 1 ({other}).", console.SelectTitles.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public void RemoveWorkingCopy_Decline_Keeps()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        string other = Path.Combine(root.Path, "Active Work 1", "ProjectCodeArc");
        Directory.CreateDirectory(other);
        WriteCopies(context, new WorkingCopy(other, null, null));
        FakeConsoleInteraction console = new([], ["Project Management", "Remove Working Copy", $"Active Work 1 — {other} — (none) — last seen unknown", "No", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.Equal([other], CopyPaths(context));
    }

    [Fact]
    public void RemoveWorkingCopy_CurrentCopy_Refused()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        WriteCopies(context, new WorkingCopy(root.Path, "main", null));
        FakeConsoleInteraction console = new([], ["Project Management", "Remove Working Copy", $"{Path.GetFileName(root.Path)} — {root.Path} — main — last seen unknown", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.Equal([root.Path], CopyPaths(context));
        Assert.StartsWith("This is the working copy DevCraft is running in; it cannot be removed.", console.SelectTitles.Last(), StringComparison.Ordinal);
    }

    [Fact]
    public void RemoveWorkingCopy_MissingFolder_Flagged()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        string gone = Path.Combine(root.Path, "Active Work 3", "ProjectCodeArc");
        WriteCopies(context, new WorkingCopy(gone, "story/3", null));
        FakeConsoleInteraction console = new([], ["Project Management", "Remove Working Copy", "Back", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.Contains(
            $"Active Work 3 — {gone} — story/3 — last seen unknown — missing",
            console.SelectChoices[console.SelectTitles.IndexOf("Remove Working Copy")]);
    }

    [Fact]
    public void RemoveWorkingCopy_NoCopies_ExplainsAndReturns()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        StartupContext context = MenuContext(root, profileRoot);
        FakeConsoleInteraction console = new([], ["Project Management", "Remove Working Copy", "Exit"]);

        DevCraftMenuCommand.Run(context, console, new FakeDevCraftAiSessionLauncher(), new FakeFeatureAiSessionLauncher());

        Assert.StartsWith("No working copies are recorded for this project yet.", console.SelectTitles.Last(), StringComparison.Ordinal);
    }

    private static void WriteCopies(StartupContext context, params WorkingCopy[] copies)
    {
        ProjectDevCraftConfiguration configuration = ProjectDevCraftConfigurationReader.Read(context.CurrentDirectory)!;
        SystemCentralProjectsStore.Write(
            context.ProfileDirectory,
            new SystemCentralProjectsIndex([new SystemCentralProject(configuration.ProjectKey, "Code Arc", "code-arc", "ProjectCodeArc", null, copies, [])]));
    }

    private static List<string> CopyPaths(StartupContext context)
    {
        return Assert.Single(SystemCentralProjectsStore.Read(context.ProfileDirectory).Projects).WorkingCopies.Select(copy => copy.Path).ToList();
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
        FakeConsoleInteraction console = new([], ["Project Management", "Project discovery", "OpenAI Codex (codex)", "Exit"]);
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
        FakeConsoleInteraction console = new([], ["Project Management", "Project discovery", "OpenAI Codex (codex)", "Exit"]);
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
    public void RunMainMenuShowsProjectManagementInsteadOfProjectActions()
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
        Assert.Contains("Project Management", mainChoices);
        Assert.DoesNotContain("Project discovery", mainChoices);
        Assert.DoesNotContain("Project design", mainChoices);
        Assert.DoesNotContain("Project theme", mainChoices);
        Assert.DoesNotContain("Project setup", mainChoices);
        Assert.DoesNotContain("Create Project", mainChoices);
    }

    [Fact]
    public void RunProjectManagementShowsProjectActionsWithBack()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Project Management", "Back", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        int projectManagementIndex = console.SelectTitles.FindIndex(title => title == "Project Management");
        IReadOnlyList<string> choices = console.SelectChoices[projectManagementIndex];
        Assert.Equal(["Project discovery", "Project design", "Project theme", "Project setup", "Create Project", "Import SpecKit Constitution", "Infer Project Details", "Remove Working Copy", "Back"], choices);
        Assert.Contains("What do you want to work on?", console.SelectTitles.Last());
        Assert.Empty(launcher.Instructions);
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunProjectManagementReturnsToMainMenuAfterProjectHandoff()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Project Management", "Project design", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        string instruction = Assert.Single(launcher.Instructions);
        Assert.Contains("project design", instruction, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("What do you want to work on?", console.SelectTitles.Last());
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunCreateProjectLaunchesWithSelectedProjectType()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        using TestDirectory sourceRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(profile, "project-types"));
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(
            Path.Combine(profile, "project-types", "web-api.md"),
            """
            # Web API

            ## Purpose

            Create a service-oriented HTTP API.
            """);
        ProfileStructureInitializer.Ensure(profile, sourceRoot.Path);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Project Management", "Create Project", "Web API (web-api)", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        string instruction = Assert.Single(launcher.Instructions);
        Assert.Contains("create a project", instruction, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Web API", instruction);
        Assert.Contains(Path.Combine(profile, "project-types", "web-api.md"), instruction);
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunCreateProjectWithoutProjectTypesReturnsToWorkMenu()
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
        FakeConsoleInteraction console = new([], ["Project Management", "Create Project", "Project Management", "Project discovery", "OpenAI Codex (codex)", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        Assert.Contains(
            console.SelectTitles,
            title => title.Contains("There are no project types in the catalog", StringComparison.OrdinalIgnoreCase));
        string instruction = Assert.Single(launcher.Instructions);
        Assert.Contains("project discovery", instruction, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(featureLauncher.Launches);
    }

    [Fact]
    public void RunCreateProjectBackReturnsToMainMenu()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        using TestDirectory sourceRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(profile, "project-types"));
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(
            Path.Combine(profile, "project-types", "web-api.md"),
            """
            # Web API

            ## Purpose

            Create a service-oriented HTTP API.
            """);
        ProfileStructureInitializer.Ensure(profile, sourceRoot.Path);
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        StartupContext context = new(root.Path, profile, Path.Combine(profile, "soul.md"));
        FakeConsoleInteraction console = new([], ["Project Management", "Create Project", "Back", "Exit"]);
        FakeDevCraftAiSessionLauncher launcher = new();
        FakeFeatureAiSessionLauncher featureLauncher = new();

        DevCraftMenuCommand.Run(context, console, launcher, featureLauncher);

        Assert.Contains("Select a project type", console.SelectTitles);
        int projectTypeIndex = console.SelectTitles.FindIndex(title => title == "Select a project type");
        Assert.Contains("Back", console.SelectChoices[projectTypeIndex]);
        Assert.Empty(launcher.Instructions);
        Assert.Empty(featureLauncher.Launches);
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
