using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class DevCraftRepositoryUpgradePromptBuilderTests
{
    [Fact]
    public void BuildListsEachLegacyFolderPath()
    {
        using TestDirectory root = new();

        string prompt = DevCraftRepositoryUpgradePromptBuilder.Build(Request(root.Path), ["0001-Login", "0002-Billing"]);

        Assert.Contains(Path.Combine(root.Path, ".devcraft", "features", "0001-Login"), prompt);
        Assert.Contains(Path.Combine(root.Path, ".devcraft", "features", "0002-Billing"), prompt);
    }

    [Fact]
    public void BuildIsReadOnlyAndNonInteractive()
    {
        using TestDirectory root = new();

        string prompt = DevCraftRepositoryUpgradePromptBuilder.Build(Request(root.Path), ["0001-Login"]);

        Assert.Contains("non-interactive", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Do not create, edit, move, or delete any file", prompt);
    }

    [Fact]
    public void BuildIncludesVersionsAndStatusValues()
    {
        using TestDirectory root = new();

        string prompt = DevCraftRepositoryUpgradePromptBuilder.Build(Request(root.Path), ["0001-Login"]);

        Assert.Contains("1.0.0-beta.24", prompt);
        Assert.Contains("1.0.0-beta.10", prompt);
        Assert.Contains("Discovery | Clarification | Research | Planning | Analysis | Implementation | Complete", prompt);
    }

    [Fact]
    public void BuildDescribesFeatureJsonContract()
    {
        using TestDirectory root = new();

        string prompt = DevCraftRepositoryUpgradePromptBuilder.Build(Request(root.Path), ["0001-Login"]);

        Assert.Contains("\"success\": true", prompt);
        Assert.Contains("\"legacyFolder\"", prompt);
        Assert.Contains("\"shortDescription\"", prompt);
        Assert.Contains("\"workItemId\"", prompt);
        Assert.Contains("\"externalReference\"", prompt);
    }

    private static DevCraftRepositoryUpgradeRequest Request(string root)
    {
        string profile = Path.Combine(root, "profile", ".DevCraft");

        return new DevCraftRepositoryUpgradeRequest(
            new StartupContext(root, profile, Path.Combine(profile, "soul.md")),
            new ProjectDevCraftConfiguration(Guid.NewGuid().ToString(), null, "features.json", new ProjectProfile("Sample", "Purpose", "Description"), []),
            "1.0.0-beta.24",
            "1.0.0-beta.10",
            FeatureStorageMode.SystemCentral);
    }
}
