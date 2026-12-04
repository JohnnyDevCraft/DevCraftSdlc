using DevCraft.Cli.Agents;
using DevCraft.Cli.Situation;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12.Situation;

/// <summary>TEST-058: situational guidance points at the API and MCP tools only, and nothing writes situation files.</summary>
[Collection("Service")]
public sealed class SituationalGuidanceTests : IClassFixture<ServiceFactory>
{
    private const string Token = "secret-token-value-0123456789";
    private readonly ServiceFactory _factory;

    public SituationalGuidanceTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public void NoFileOrMongoTextInAnyPrompt()
    {
        using TestDirectory root = new();
        string profile = Directory.CreateDirectory(Path.Combine(root.Path, ".DevCraft")).FullName;
        string tokenFile = Path.Combine(root.Path, "api-token");
        File.WriteAllText(tokenFile, Token);
        var context = new PreambleContext(profile, "http://127.0.0.1:5517", tokenFile);
        string conversation = SituationConversationPromptBuilder.Build(
            DevCraftAgentPreamble.DesktopInstructions(context, DevCraftAgentPreamble.SituationalAwareness()),
            [new Person { FirstName = "Ada" }], [new SALogEntry { Contents = "note" }], [new LogSummary { Contents = "week" }]);
        string desktop = DevCraftAgentPreamble.DesktopInstructions(context, DevCraftAgentPreamble.SituationalAwareness()); // as GET /api/agent-instructions builds it when enabled
        string handoff = AgentHandoffPromptBuilder.Build(
            new StartupContext(root.Path, profile, Path.Combine(profile, "soul.md")),
            new ProjectDevCraftConfiguration("key", FeatureStorageMode.SystemCentral, "features.json", new ProjectProfile("P", "", ""), []),
            null, "Start a situational conversation with the user.", "", situationEnabled: true);

        foreach (string text in new[] { conversation, desktop, handoff })
        {
            string section = SituationalSection(text);
            Assert.NotEmpty(section);
            Assert.DoesNotContain(".json", section);
            Assert.DoesNotContain("situation/", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Path.Combine("situation", "people"), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("mongo", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("connection string", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SituationConnection", text);
            Assert.DoesNotContain(Token, text);
            Assert.Contains("/api/sa-log", section);
        }
    }

    [Fact]
    public void SectionOmittedFromCliPromptsWhenDisabled()
    {
        using TestDirectory root = new();
        var context = new PreambleContext(root.Path, "http://127.0.0.1:5517", "/data/api-token");

        Assert.Equal("", SituationPromptContextBuilder.Build(situationEnabled: false));
        Assert.DoesNotContain(DevCraftAgentPreamble.SituationalHeading, DevCraftAgentPreamble.DesktopInstructions(context, null));
    }

    [Fact]
    public void HandoffCreatesNoSituationFiles()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var before = harness.Files();

        AgentHandoffPromptBuilder.Build(
            new StartupContext(harness.LaunchDirectory, harness.ProfileDirectory, Path.Combine(harness.ProfileDirectory, "soul.md")),
            new ProjectDevCraftConfiguration("key", FeatureStorageMode.SystemCentral, "features.json", new ProjectProfile("P", "", ""), []),
            null, "Start a situational conversation with the user.", "", situationEnabled: true);
        var console = new FakeConsoleInteraction([], ["Claude Code", "sonnet", "high"]);
        _factory.WithDb(db =>
        {
            if (!db.AgentSystems.Any(s => s.Name == "Claude Code"))
            {
                db.AgentSystems.Add(TestData.System("Claude Code"));
                db.SaveChanges();
            }

            return 0;
        });
        var runner = new FakeInteractiveProcessRunner();
        new SituationConversation(harness.Session(console),
            new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console)).Run();

        Assert.Single(runner.Runs);
        Assert.Equal(before, harness.Files());
        Assert.False(Directory.Exists(Path.Combine(harness.ProfileDirectory, "situation")));
    }

    [Fact]
    public void NoRuntimeReferenceToLegacySituationStore()
    {
        string source = Path.Combine(RepositoryRoot(), "src");
        string[] allowed = ["V1Migrator.cs", "MongoSituationStore.cs", "SituationStoreFactory.cs"];

        var offenders = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !allowed.Contains(Path.GetFileName(f)))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("MongoSituationStore") || text.Contains("SituationStoreFactory")))
            .Select(f => Path.GetRelativePath(source, f))
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>From the situational heading to the next blank-line-separated section that is not part of it.</summary>
    private static string SituationalSection(string text)
    {
        string normalized = text.ReplaceLineEndings("\n");
        int start = normalized.IndexOf(DevCraftAgentPreamble.SituationalHeading, StringComparison.Ordinal);
        if (start < 0)
        {
            return "";
        }

        int end = normalized.IndexOf("\n\n", start, StringComparison.Ordinal);
        return end < 0 ? normalized[start..] : normalized[start..end];
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("DevCraft.slnx not found above the test output.");
    }
}
