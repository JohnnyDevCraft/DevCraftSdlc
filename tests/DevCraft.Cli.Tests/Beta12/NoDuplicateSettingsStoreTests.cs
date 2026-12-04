using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TEST-066 (TASK-095, R1.8): settings live only in the service's AppConfig.json. No CLI screen writes the
/// profile <c>configure.json</c> situation, feature type, Git tooling or supported client keys, or the soul's default agent.
/// </summary>
public sealed class NoDuplicateSettingsStoreTests : IDisposable
{
    /// <summary>
    /// Writers still allowed, each with its reason. The Phase 5 and Phase 6 entries go when those packages replace
    /// <c>devcraft select-agent</c> (TASK-061) and <c>devcraft merge</c> (Library import); see results-phase8.md.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> AllowedWriters = new Dictionary<string, string>
    {
        ["ProfileStructureInitializer.cs"] = "creates the profile at first run and in -force repair, keeping existing values (TASK-107)",
        ["ProfileConfigurationReader.cs"] = "normalizes values it reads; writes nothing",
        ["DevCraftProfileConfiguration.cs"] = "the record's own defaults",
        ["DevCraftProfileConfigurationWriter.cs"] = "the writer itself",
        ["SoulDefaultAgentStore.cs"] = "the store itself",
        ["V1Migrator.cs"] = "devcraft migrate copies profile values into AppConfig.json; it reads the profile only",
        ["CatalogMergeCommand.cs"] = "devcraft merge; replaced by Library > Import Existing Library in Phase 6",
        ["AgentSelectionCommand.cs"] = "devcraft select-agent; redirected to Agents > Agent Systems in Phase 5 (TASK-061)",
    };

    private static readonly Regex Writer = new(
        @"DevCraftProfileConfigurationWriter\.Write\(|SoulDefaultAgentStore\.Write\(|\b(SituationEnabled|SituationScale|SituationStorage|SituationConnection|FeatureTypes|GitTooling|SupportedClients)\s*=(?![=>])",
        RegexOptions.Compiled);

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-no-dup-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void NoCliScreenWritesProfileConfigureJson()
    {
        SettingsDependencies dependencies = SettingsTestDependencies.Create(_folder);
        string configure = SettingsTestDependencies.ProfileConfigurePath(_folder);
        string soul = Path.Combine(Path.GetDirectoryName(configure)!, "soul.md");
        string before = Hash(configure);
        string soulBefore = Hash(soul);
        var api = new FakeApi()
            .On("GET", "/api/settings", SettingsTestData.Settings())
            .On("GET", "/api/health", new { status = "ok", version = "2.0.0", dataFolder = _folder, appConfig = "AppConfig.json" })
            .On("GET", "/api/service-log/dates", Array.Empty<string>())
            .On("POST", "/api/agent-systems/scan", new { found = new[] { "Claude" }, missing = Array.Empty<string>() })
            .On("GET", "/api/terminals", new { platform = "MacOS", @default = "terminal", selected = "", terminals = Array.Empty<object>() })
            .On("GET", "/api/agent-instructions", new { text = "instructions", mcp = (object?)null })
            .On("GET", "/api/trello/connection", new { hasApiKey = false, connected = false, username = (string?)null, error = (string?)null });
        var console = new FakeConsoleInteraction([],
        [
            SettingsMenu.EditSettings, SettingsEditor.Back,
            SettingsMenu.Service, ServiceControlScreen.Status, ServiceControlScreen.Back,
            SettingsMenu.ServiceLog,
            SettingsMenu.RescanAgents,
            SettingsMenu.RescanTerminals,
            SettingsMenu.DesktopInstructions, AgentInstructionsScreen.Back,
            SettingsMenu.ImportLibraryFolder, SettingsMenu.ImportLibraryUrl, SettingsMenu.ImportSituationLogs,
            SettingsMenu.Trello, TrelloScreen.Back,
            SettingsMenu.EditSoul,
            SettingsMenu.Back,
        ]);

        new SettingsMenu(dependencies).Run(CliSessions.Create(api, console));

        Assert.Equal(SettingsMenu.Entries.Count, console.SelectTitles.Count(t => t == Menus.MainMenu.Settings));
        Assert.Equal(before, Hash(configure));
        Assert.Equal(soulBefore, Hash(soul));
        Assert.DoesNotContain(api.Requests, r => r.Method is "PUT" or "POST" && r.Path != "/api/agent-systems/scan");
    }

    [Fact]
    public void NoCliSourceWritesTheListedProfileKeys()
    {
        List<string> offenders = [.. SourceTree.CSharp("DevCraft.Cli")
            .Where(file => !AllowedWriters.ContainsKey(file.Key) && Writer.IsMatch(file.Value))
            .Select(file => $"{file.Key}: {Writer.Match(file.Value).Value}")];

        Assert.Empty(offenders);
    }

    [Fact]
    public void SettingsAndMenusNeverTouchTheProfileConfiguration()
    {
        Regex profile = new(@"ProfileConfigurationReader|DevCraftProfileConfigurationWriter|SoulDefaultAgentStore|configure\.json""");
        List<string> offenders = [.. SourceTree.CSharp("DevCraft.Cli/Settings").Concat(SourceTree.CSharp("DevCraft.Cli/Menus"))
            .Where(file => profile.IsMatch(file.Value))
            .Select(file => file.Key)];

        Assert.Empty(offenders);
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
