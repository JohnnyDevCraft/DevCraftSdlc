using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class DevCraftRepositoryUpgraderTests
{
    private const string LegacyFolder = "0003-LegacyLogin";
    private const string SpecText = "# Legacy login\n\nOperator-authored spec text.\n";

    [Fact]
    public void NoLegacyFoldersMeansNoAgentRun()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        FakeRepositoryDocumentAgent agent = new();

        DevCraftRepositoryUpgradeResult result = repository.Upgrade(agent);

        Assert.True(result.Success);
        Assert.Empty(agent.Prompts);
    }

    [Fact]
    public void UsesSoulDefaultAgent()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral, soulAgent: "Claude AI");
        repository.AddLegacyFolder();
        FakeRepositoryDocumentAgent agent = new() { Response = Describe(LegacyFolder) };

        repository.Upgrade(agent);

        Assert.Equal("claude-code", Assert.Single(agent.Clients).Slug);
    }

    [Fact]
    public void PromptNamesLegacyFoldersAndForbidsWrites()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();
        FakeRepositoryDocumentAgent agent = new() { Response = Describe(LegacyFolder) };

        repository.Upgrade(agent);

        string prompt = Assert.Single(agent.Prompts);
        Assert.Contains(LegacyFolder, prompt);
        Assert.Contains("Do not create, edit, move, or delete any file", prompt);
    }

    [Fact]
    public void SystemCentralMovesLegacyFolderUnchangedIntoProfileGuidFolder()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();

        DevCraftRepositoryUpgradeResult result = repository.Upgrade(new FakeRepositoryDocumentAgent { Response = Describe(LegacyFolder) });

        Assert.True(result.Success);
        DevCraftFeature feature = Assert.Single(repository.CentralFeatures());
        Assert.True(Guid.TryParse(feature.FolderName, out _));
        Assert.Equal(SpecText, File.ReadAllText(Path.Combine(repository.Profile, "features", feature.FolderName, "spec.md")));
        Assert.False(Directory.Exists(repository.LegacyPath));
    }

    [Fact]
    public void RecordsAgentFeatureDetails()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();

        repository.Upgrade(new FakeRepositoryDocumentAgent { Response = Describe(LegacyFolder) });

        DevCraftFeature feature = Assert.Single(repository.CentralFeatures());
        Assert.Equal("Legacy Login", feature.Name);
        Assert.Equal("legacy-login", feature.Slug);
        Assert.Equal("Complete", feature.Status);
        Assert.Equal("4521", feature.WorkItemId);
        Assert.Equal(FeatureStorageMode.SystemCentral, feature.StorageType);
    }

    [Fact]
    public void RepoCentralKeepsArtifactsInRepositoryGuidFolder()
    {
        using Repository repository = new(FeatureStorageMode.RepoCentral);
        repository.AddLegacyFolder();

        repository.Upgrade(new FakeRepositoryDocumentAgent { Response = Describe(LegacyFolder) }, FeatureStorageMode.RepoCentral);

        DevCraftFeature feature = Assert.Single(ProjectDevCraftConfigurationReader.Read(repository.Root)!.Features);
        Assert.Equal(FeatureStorageMode.RepoCentral, feature.StorageType);
        Assert.Equal(SpecText, File.ReadAllText(Path.Combine(repository.Root, ".devcraft", "features", feature.FolderName, "spec.md")));
        Assert.False(Directory.Exists(repository.LegacyPath));
    }

    [Fact]
    public void FolderTheAgentLeftOutStaysAndFailsTheUpgrade()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();

        DevCraftRepositoryUpgradeResult result = repository.Upgrade(new FakeRepositoryDocumentAgent());

        Assert.False(result.Success);
        Assert.Contains(LegacyFolder, Assert.Single(result.SkippedFeatures));
        Assert.True(File.Exists(Path.Combine(repository.LegacyPath, "spec.md")));
    }

    [Fact]
    public void FolderOutsideTheLegacyListIsIgnored()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();
        string outside = Path.Combine(repository.Root, "src");
        Directory.CreateDirectory(outside);

        repository.Upgrade(new FakeRepositoryDocumentAgent { Response = Describe(LegacyFolder, "../../src") });

        Assert.Single(repository.CentralFeatures());
        Assert.True(Directory.Exists(outside));
    }

    [Fact]
    public void IndexedNonGuidFolderIsNotLegacy()
    {
        using Repository repository = new(FeatureStorageMode.RepoCentral);
        repository.AddLegacyFolder();
        ProjectDevCraftConfiguration configuration = ProjectDevCraftConfigurationReader.Read(repository.Root)!;
        ProjectDevCraftConfigurationStore.Write(repository.Root, configuration with
        {
            Features = [new DevCraftFeature("Legacy Login", "legacy-login", "", LegacyFolder, FeatureStorageMode.RepoCentral, null)],
        });
        FakeRepositoryDocumentAgent agent = new();

        repository.Upgrade(agent, FeatureStorageMode.RepoCentral);

        Assert.Empty(agent.Prompts);
        Assert.True(Directory.Exists(repository.LegacyPath));
    }

    [Fact]
    public void AgentReportedFailureMovesNothing()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();

        DevCraftRepositoryUpgradeResult result = repository.Upgrade(new FakeRepositoryDocumentAgent
        {
            Response = """{ "success": false, "summary": "Could not read the folders." }""",
        });

        Assert.False(result.Success);
        Assert.Equal("Could not read the folders.", result.Summary);
        Assert.True(Directory.Exists(repository.LegacyPath));
    }

    [Fact]
    public void InvalidAgentJsonFailsWithoutMoving()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();

        DevCraftRepositoryUpgradeResult result = repository.Upgrade(new FakeRepositoryDocumentAgent { Response = "I moved everything for you." });

        Assert.False(result.Success);
        Assert.True(Directory.Exists(repository.LegacyPath));
    }

    [Fact]
    public void FencedAgentJsonIsAccepted()
    {
        using Repository repository = new(FeatureStorageMode.SystemCentral);
        repository.AddLegacyFolder();

        DevCraftRepositoryUpgradeResult result = repository.Upgrade(new FakeRepositoryDocumentAgent
        {
            Response = $"Here you go:\n```json\n{Describe(LegacyFolder)}\n```",
        });

        Assert.True(result.Success);
    }

    private static string Describe(params string[] folders)
    {
        IEnumerable<string> features = folders.Select(folder => $$"""
            { "legacyFolder": "{{folder}}", "name": "Legacy Login", "shortDescription": "Sign in.", "status": "Complete", "workItemId": "4521", "externalReference": null }
            """);

        return $$"""{ "success": true, "summary": "Described.", "features": [{{string.Join(",", features)}}] }""";
    }

    private sealed class Repository : IDisposable
    {
        private readonly TestDirectory root = new();
        private readonly TestDirectory profileRoot = new();

        public Repository(string storage, string soulAgent = "Codex")
        {
            Profile = Path.Combine(profileRoot.Path, ".DevCraft");
            Directory.CreateDirectory(Profile);
            File.WriteAllText(Path.Combine(Profile, "soul.md"), $"- Default terminal AI agent: {soulAgent}");
            Directory.CreateDirectory(Path.Combine(Root, ".devcraft", "features"));
            ProjectDevCraftConfigurationStore.Write(Root, new ProjectDevCraftConfiguration(
                Guid.NewGuid().ToString(),
                storage,
                "features.json",
                new ProjectProfile("Sample", "Purpose.", "Description."),
                []));
        }

        public string Root => root.Path;

        public string Profile { get; }

        public string LegacyPath => Path.Combine(Root, ".devcraft", "features", LegacyFolder);

        public void AddLegacyFolder()
        {
            Directory.CreateDirectory(LegacyPath);
            File.WriteAllText(Path.Combine(LegacyPath, "spec.md"), SpecText);
        }

        public DevCraftRepositoryUpgradeResult Upgrade(FakeRepositoryDocumentAgent agent, string storage = FeatureStorageMode.SystemCentral)
        {
            StartupContext context = new(Root, Profile, Path.Combine(Profile, "soul.md"));
            DevCraftRepositoryUpgradeRequest request = new(
                context,
                ProjectDevCraftConfigurationReader.Read(Root)!,
                DevCraftCurrentVersionProvider.Get(),
                null,
                storage);

            return new DevCraftRepositoryUpgrader(agent, new FakeGitRunner()).Upgrade(request, new FakeConsoleInteraction([]));
        }

        public IReadOnlyList<DevCraftFeature> CentralFeatures()
        {
            string key = ProjectDevCraftConfigurationReader.Read(Root)!.ProjectKey;

            return SystemCentralProjectsStore.Read(Profile).Projects.Single(project => project.ProjectKey == key).Features;
        }

        public void Dispose()
        {
            root.Dispose();
            profileRoot.Dispose();
        }
    }
}
