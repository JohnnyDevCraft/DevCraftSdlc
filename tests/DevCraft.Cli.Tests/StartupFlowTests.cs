using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class StartupFlowTests
{
    private static readonly ProjectProfile SampleProfile = new(
        "Sample",
        "Help operators validate DevCraft startup behavior.",
        "Sample is a small project used to exercise DevCraft initialization.");

    [Fact]
    public void RunCreatesMissingSoulFileAndReportsReadyForEmptyFolder()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new(
        [
            "John",
            "Jarvis",
        ]);
        console.EnqueueValueEdit("Empty Project");
        console.EnqueueTextEdit("I build software.");
        console.EnqueueTextEdit("Be concise.");
        console.EnqueueTextEdit("A project created from an empty folder.");
        FakeAiProjectScanner scanner = new(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null)));
        StartupFlow flow = new(console, scanner, () =>
        [
            new TerminalAgent(TerminalAgentKind.Codex, "Codex", "codex", true),
        ]);

        flow.Run(context);

        Assert.True(File.Exists(soul));
        Assert.Contains("Default terminal AI agent: Codex", File.ReadAllText(soul));
        Assert.Contains(console.StatusMessages, message => message == "Folder ready for DevCraft");
        Assert.Contains("Scanning for profile...", console.StartupStages);
        Assert.Contains("Scanning for soul...", console.StartupStages);
        Assert.Contains("Checking for code...", console.StartupStages);
        Assert.Contains("Checking for SDLC...", console.StartupStages);
        Assert.Contains("No SDLC workflow detected.", console.StartupStages);
        Assert.True(Directory.Exists(Path.Combine(root.Path, ".devcraft")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "AGENT.md")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "configure.json")));
        Assert.Contains("# Empty Project", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md")));
        Assert.Contains("A project created from an empty folder.", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md")));
        Assert.False(scanner.WasCalled);
    }

    [Fact]
    public void RunCreatesMissingProfileBeforeSoulSetup()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new(
        [
            "John",
            "Jarvis",
        ]);
        console.EnqueueValueEdit("Fresh Project");
        console.EnqueueTextEdit("I build software.");
        console.EnqueueTextEdit("Be concise.");
        console.EnqueueTextEdit("A fresh profile startup project.");
        FakeAiProjectScanner scanner = new(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null)));
        StartupFlow flow = new(console, scanner, () =>
        [
            new TerminalAgent(TerminalAgentKind.Codex, "Codex", "codex", true),
        ]);

        flow.Run(context);

        Assert.True(Directory.Exists(profile));
        Assert.True(Directory.Exists(Path.Combine(profile, "skills")));
        Assert.True(Directory.Exists(Path.Combine(profile, "standards")));
        Assert.True(Directory.Exists(Path.Combine(profile, "architectures")));
        Assert.True(Directory.Exists(Path.Combine(profile, "templates")));
        Assert.True(Directory.Exists(Path.Combine(profile, "project-types")));
        Assert.True(File.Exists(Path.Combine(profile, "configure.json")));
        Assert.True(File.Exists(soul));
        Assert.Contains(console.StatusMessages, message => message.StartsWith("Profile folder created:", StringComparison.Ordinal));
    }

    [Fact]
    public void RunScansFolderWithNonHiddenFile()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(Path.Combine(root.Path, "Program.cs"), "Console.WriteLine();");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        ProjectScanResult scanResult = new(
        SampleProfile,
        [
            new DetectedProject("Sample", ".NET console app"),
        ],
        new AiSdlcDetection(false, null));
        FakeAiProjectScanner scanner = new(scanResult);
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context);

        Assert.Contains(console.StatusMessages, message => message == "Folder has code");
        Assert.Contains("Folder has code.", console.StartupStages);
        Assert.Contains(console.StatusMessages, message => message == "Scanning folder with Codex...");
        Assert.True(Directory.Exists(Path.Combine(root.Path, ".devcraft")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "configure.json")));
        Assert.Contains("Sample is a small project", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md")));
        Assert.True(scanner.WasCalled);
    }

    [Fact]
    public void RunLetsOperatorOverrideAiProjectProfileBeforeInstalling()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(Path.Combine(root.Path, "Program.cs"), "Console.WriteLine();");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        console.EnqueueValueEdit("Operator Project");
        console.EnqueueTextEdit("Operator description.");
        ProjectScanResult scanResult = new(
            SampleProfile,
            [
                new DetectedProject("Sample", ".NET console app"),
            ],
            new AiSdlcDetection(false, null));
        FakeAiProjectScanner scanner = new(scanResult);
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context);

        string readme = File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md"));
        Assert.Contains("# Operator Project", readme);
        Assert.Contains("Operator description.", readme);
        Assert.DoesNotContain("# Sample", readme);
    }

    [Fact]
    public void NewProjectPrefillsFolderNameAndAcceptsItUnchanged()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateEmptyFolderStartup(root, profileRoot);
        string folderName = Path.GetFileName(root.Path);

        new StartupFlow(console, EmptyScanner(), () => []).Run(context);

        Assert.Equal([folderName], console.ValueEditInitialValues);
        Assert.Empty(console.AskPrompts);
        Assert.Contains($"# {folderName}", ReadReadme(root));
    }

    [Fact]
    public void NewProjectUsesEditedName()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateEmptyFolderStartup(root, profileRoot);
        console.EnqueueValueEdit("Edited Name");

        new StartupFlow(console, EmptyScanner(), () => []).Run(context);

        Assert.Contains("# Edited Name", ReadReadme(root));
    }

    [Fact]
    public void ProjectProfileCancelKeepsDefaults()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateEmptyFolderStartup(root, profileRoot);
        console.EnqueueValueEdit("Changed", saved: false);
        console.EnqueueTextEdit("Changed description", saved: false);

        new StartupFlow(console, EmptyScanner(), () => []).Run(context);

        string readme = ReadReadme(root);
        Assert.Contains($"# {Path.GetFileName(root.Path)}", readme);
        Assert.DoesNotContain("Changed", readme);
    }

    [Fact]
    public void ProjectProfileWhitespaceNameRequiresEntry()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateEmptyFolderStartup(root, profileRoot);
        console.EnqueueValueEdit("   ");
        console.EnqueueValueEdit("Named Project");

        new StartupFlow(console, EmptyScanner(), () => []).Run(context);

        Assert.Contains("Project name is required.", console.StatusMessages);
        Assert.Equal(2, console.ValueEditTitles.Count);
        Assert.Contains("# Named Project", ReadReadme(root));
    }

    [Fact]
    public void ProjectProfileWithoutDeterminableNameRequiresEntry()
    {
        string fileSystemRoot = Path.GetPathRoot(Path.GetTempPath())!;

        Assert.Equal(string.Empty, StartupFlow.DefaultProjectName(fileSystemRoot));
    }

    [Fact]
    public void AiScannedProjectPrefillsSuggestedNameAndDescription()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateCodeFolderStartup(root, profileRoot);

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => []).Run(context);

        Assert.Equal(["Sample"], console.ValueEditInitialValues);
        Assert.Equal([SampleProfile.Description], console.TextEditInitialTexts);
        Assert.Contains("# Sample", ReadReadme(root));
    }

    [Fact]
    public void AiScannedProjectFallsBackToFolderNameWhenSuggestionBlank()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateCodeFolderStartup(root, profileRoot);
        ProjectProfile blankName = SampleProfile with { Name = "  " };

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(blankName, [], new AiSdlcDetection(false, null))), () => []).Run(context);

        Assert.Equal([Path.GetFileName(root.Path)], console.ValueEditInitialValues);
    }

    [Fact]
    public void AiScannedProjectDoesNotShowSuggestionMenu()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        (StartupContext context, FakeConsoleInteraction console) = CreateCodeFolderStartup(root, profileRoot);

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => []).Run(context);

        Assert.DoesNotContain(console.SelectChoices.SelectMany(choices => choices), choice => choice.StartsWith("Use AI suggestion", StringComparison.Ordinal));
        Assert.Empty(console.AskPrompts);
    }

    private static FakeAiProjectScanner EmptyScanner()
    {
        return new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null)));
    }

    private static (StartupContext Context, FakeConsoleInteraction Console) CreateEmptyFolderStartup(TestDirectory root, TestDirectory profileRoot)
    {
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");

        return (new StartupContext(root.Path, profile, soul), new FakeConsoleInteraction([]));
    }

    private static (StartupContext Context, FakeConsoleInteraction Console) CreateCodeFolderStartup(TestDirectory root, TestDirectory profileRoot)
    {
        (StartupContext context, FakeConsoleInteraction console) = CreateEmptyFolderStartup(root, profileRoot);
        File.WriteAllText(Path.Combine(root.Path, "Program.cs"), "Console.WriteLine();");

        return (context, console);
    }

    private static string ReadReadme(TestDirectory root)
    {
        return File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md"));
    }

    [Fact]
    public void RunDoesNotInstallDevCraftWhenAiDetectsSdlc()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(Path.Combine(root.Path, "Program.cs"), "Console.WriteLine();");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        ProjectScanResult scanResult = new(
            SampleProfile,
            [],
            new AiSdlcDetection(true, "Spec Kit"));
        FakeAiProjectScanner scanner = new(scanResult);
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context);

        Assert.False(Directory.Exists(Path.Combine(root.Path, ".devcraft")));
        Assert.True(scanner.WasCalled);
    }

    [Fact]
    public void RunReportsAiScanFailureWithoutThrowing()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(Path.Combine(root.Path, "Program.cs"), "Console.WriteLine();");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        StartupFlow flow = new(console, new ThrowingAiProjectScanner(), () => []);

        flow.Run(context);

        Assert.Contains(console.StatusMessages, message => message.StartsWith("AI project scan failed:", StringComparison.Ordinal));
    }

    [Fact]
    public void RunReportsHiddenSdlcMarkersWithoutCallingAiScan()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".specify"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        FakeAiProjectScanner scanner = new(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null)));
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context);

        Assert.Contains(console.StatusMessages, message => message == "Folder has SDLC workflow markers");
        Assert.DoesNotContain(console.StatusMessages, message => message == "Folder ready for DevCraft");
        Assert.False(Directory.Exists(Path.Combine(root.Path, ".devcraft")));
        Assert.False(scanner.WasCalled);
    }

    [Fact]
    public void RunInstallsDevCraftWhenForcedDespiteOtherSdlcMarkers()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".specify"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        console.EnqueueValueEdit("Forced Project");
        FakeAiProjectScanner scanner = new(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null)));
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context, forceInstall: true);

        Assert.True(Directory.Exists(Path.Combine(root.Path, ".devcraft")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "configure.json")));
        Assert.Equal(DevCraftCurrentVersionProvider.Get(), File.ReadAllText(Path.Combine(root.Path, ".devcraft", "version")).Trim());
        Assert.False(File.Exists(Path.Combine(root.Path, "AGENT.md")));
        Assert.True(Directory.Exists(Path.Combine(root.Path, ".specify")));
        Assert.False(scanner.WasCalled);
    }

    [Fact]
    public void RunInstallsDevCraftWhenForcedInCodeFolderWithoutScanning()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(root.Path, "Program.cs"), "Console.WriteLine(\"hello\");");
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        console.EnqueueValueEdit("Forced Code Project");
        FakeAiProjectScanner scanner = new(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(true, "Other AI workflow")));
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context, forceInstall: true);

        Assert.True(Directory.Exists(Path.Combine(root.Path, ".devcraft")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "configure.json")));
        Assert.Equal(DevCraftCurrentVersionProvider.Get(), File.ReadAllText(Path.Combine(root.Path, ".devcraft", "version")).Trim());
        Assert.False(File.Exists(Path.Combine(root.Path, "AGENT.md")));
        Assert.False(scanner.WasCalled);
    }

    [Fact]
    public void RunForceInCurrentDevCraftFolderDoesNotLaunchUpgradeAgent()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        DevCraftRepositoryVersionStore.Write(root.Path, DevCraftCurrentVersionProvider.Get());
        AddLegacyFeatureFolder(root.Path);
        FakeConsoleInteraction console = new([]);
        FakeRepositoryDocumentAgent agent = new();

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], agent, new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.True(shouldContinue);
        Assert.Empty(agent.Prompts);
        Assert.Contains(console.StatusMessages, message => message.Contains("current", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RunForceInMissingVersionDevCraftFolderWritesVersion()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        FakeConsoleInteraction console = new([]);
        FakeRepositoryDocumentAgent agent = new();

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], agent, new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.True(shouldContinue);
        Assert.Equal(DevCraftCurrentVersionProvider.Get(), DevCraftRepositoryVersionStore.Read(root.Path));
    }

    [Fact]
    public void RunForceWithoutLegacyFeatureFoldersRunsNoAgent()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        FakeConsoleInteraction console = new([]);
        FakeRepositoryDocumentAgent agent = new();

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], agent, new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.Empty(agent.Prompts);
    }

    [Fact]
    public void RunForce_ConfigWithoutProfile_GetsFolderNameProfile()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        string key = Guid.NewGuid().ToString();
        File.WriteAllText(ProjectDevCraftConfigurationStore.PathFor(root.Path), $$"""{ "ProjectKey": "{{key}}", "SelectedFeatureStorage": "system-central" }""");
        FakeConsoleInteraction console = new([]);

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], new FakeRepositoryDocumentAgent(), new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        string saved = File.ReadAllText(ProjectDevCraftConfigurationStore.PathFor(root.Path));
        Assert.Contains("ProjectProfile", saved);
        Assert.Equal(key, ProjectDevCraftConfigurationReader.Read(root.Path)!.ProjectKey);
    }

    [Fact]
    public void RunForce_KeylessConfig_GetsKey()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(ProjectDevCraftConfigurationStore.PathFor(root.Path), """{ "SelectedFeatureStorage": "system-central" }""");
        FakeConsoleInteraction console = new([]);

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], new FakeRepositoryDocumentAgent(), new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        ProjectDevCraftConfiguration saved = ProjectDevCraftConfigurationReader.Read(root.Path)!;
        Assert.True(Guid.TryParse(saved.ProjectKey, out _));
        Assert.Equal(Path.GetFileName(root.Path), saved.ProjectProfile.Name);
    }

    [Fact]
    public void RunForce_KeylessConfigWithCurrentVersion_StillGetsKey()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(ProjectDevCraftConfigurationStore.PathFor(root.Path), """{ "SelectedFeatureStorage": "system-central" }""");
        DevCraftRepositoryVersionStore.Write(root.Path, DevCraftCurrentVersionProvider.Get());
        FakeConsoleInteraction console = new([]);

        new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], new FakeRepositoryDocumentAgent(), new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.True(Guid.TryParse(ProjectDevCraftConfigurationReader.Read(root.Path)!.ProjectKey, out _));
    }

    [Fact]
    public void RunForce_InvalidConfigJson_StopsWithReason()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        File.WriteAllText(ProjectDevCraftConfigurationStore.PathFor(root.Path), "{ not json");
        FakeConsoleInteraction console = new([]);

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], new FakeRepositoryDocumentAgent(), new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.False(shouldContinue);
        Assert.Contains(console.StatusMessages, message => message.Contains("not valid JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void RunForceInDevCraftFolderWithMissingConfigurationUpgrades()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        FakeConsoleInteraction console = new([]);

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], new FakeRepositoryDocumentAgent(), new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.True(shouldContinue);
        Assert.Equal(Path.GetFileName(root.Path), ProjectDevCraftConfigurationReader.Read(root.Path)!.ProjectProfile.Name);
        Assert.Equal(DevCraftCurrentVersionProvider.Get(), DevCraftRepositoryVersionStore.Read(root.Path));
    }

    [Fact]
    public void RunForceInOlderVersionDevCraftFolderAsksAgentAboutLegacyFeatures()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        DevCraftRepositoryVersionStore.Write(root.Path, "1.0.0-beta.10");
        AddLegacyFeatureFolder(root.Path);
        FakeConsoleInteraction console = new([]);
        FakeRepositoryDocumentAgent agent = new()
        {
            Response = """{ "success": true, "summary": "Described.", "features": [{ "legacyFolder": "0001-OldFeature", "name": "Old Feature" }] }""",
        };

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], agent, new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.True(shouldContinue);
        Assert.Contains("1.0.0-beta.10", Assert.Single(agent.Prompts));
        Assert.Equal(DevCraftCurrentVersionProvider.Get(), DevCraftRepositoryVersionStore.Read(root.Path));
    }

    [Fact]
    public void RunForceFailedUpgradeLeavesVersionUnchangedAndStopsStartup()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        DevCraftRepositoryVersionStore.Write(root.Path, "1.0.0-beta.10");
        AddLegacyFeatureFolder(root.Path);
        FakeConsoleInteraction console = new([]);
        FakeRepositoryDocumentAgent agent = new() { Response = """{ "success": false, "summary": "No agent." }""" };

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], agent, new FakeGitRunner()).Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.False(shouldContinue);
        Assert.Equal("1.0.0-beta.10", DevCraftRepositoryVersionStore.Read(root.Path));
        Assert.Contains(console.StatusMessages, message => message.Contains("upgrade failed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RunPrefersExistingDevCraftWhenOtherSdlcMarkersAlsoExist()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        Directory.CreateDirectory(Path.Combine(root.Path, ".specify"));
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        StartupContext context = new(root.Path, profile, soul);
        FakeConsoleInteraction console = new([]);
        FakeAiProjectScanner scanner = new(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null)));
        StartupFlow flow = new(console, scanner, () => []);

        flow.Run(context);

        Assert.Contains(console.StatusMessages, message => message == "Folder already uses DevCraft");
        Assert.DoesNotContain(console.StatusMessages, message => message == "Folder has SDLC workflow markers");
        Assert.False(scanner.WasCalled);
    }

    [Fact]
    public void RunInClonedDevCraftFolderRestoresMissingControlFiles()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(Path.Combine(root.Path, ".devcraft", "AGENT.md"), "# Cloned agent notes");
        FakeConsoleInteraction console = new([]);

        bool shouldContinue = new StartupFlow(console, new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [])
            .Run(new StartupContext(root.Path, profile, soul));

        Assert.True(shouldContinue);
        Assert.NotNull(ProjectDevCraftConfigurationReader.Read(root.Path));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "DISCOVERY.md")));
        Assert.True(Directory.Exists(Path.Combine(root.Path, ".devcraft", "features")));
        Assert.Equal("# Cloned agent notes", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "AGENT.md")));
        Assert.Contains(console.StatusMessages, message => message.Contains("Restored missing DevCraft files", StringComparison.Ordinal));
    }

    [Fact]
    public void RunInDevCraftFolderWithoutVersionLeavesVersionForUpgrade()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));

        new StartupFlow(new FakeConsoleInteraction([]), new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [])
            .Run(new StartupContext(root.Path, profile, soul));

        Assert.Null(DevCraftRepositoryVersionStore.Read(root.Path));
    }

    [Fact]
    public void RunForceInCurrentDevCraftFolderRestoresMissingControlFiles()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profile = Path.Combine(profileRoot.Path, ".DevCraft");
        string soul = Path.Combine(profile, "soul.md");
        Directory.CreateDirectory(profile);
        File.WriteAllText(soul, "- Default terminal AI agent: Codex");
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProjectDevCraftConfigurationWriter.WriteIfMissing(Path.Combine(root.Path, ".devcraft"), SampleProfile);
        DevCraftRepositoryVersionStore.Write(root.Path, DevCraftCurrentVersionProvider.Get());
        FakeRepositoryDocumentAgent upgrade = new();

        new StartupFlow(new FakeConsoleInteraction([]), new FakeAiProjectScanner(new ProjectScanResult(SampleProfile, [], new AiSdlcDetection(false, null))), () => [], upgrade, new FakeGitRunner())
            .Run(new StartupContext(root.Path, profile, soul), forceInstall: true);

        Assert.Empty(upgrade.Prompts);
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "GOV.md")));
    }

    private static void AddLegacyFeatureFolder(string root)
    {
        string folder = Path.Combine(root, ".devcraft", "features", "0001-OldFeature");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "spec.md"), "# Old feature");
    }
}
