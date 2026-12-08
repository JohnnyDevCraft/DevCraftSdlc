using System.Reflection;
using System.Text.Json.Nodes;
using DevCraft.Core.Mcp;
using DevCraft.Service;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// Everything that reports the product version agrees with <c>Directory.Build.props</c>, whatever version it declares.
/// Bumping the props value (and syncing the desktop npm metadata) needs no test edits. Replaces the per-release
/// Beta14 suite (WI-136).
/// </summary>
public sealed class CurrentVersionTests
{
    private static string Expected() => ProductVersionFile.Read(ProductVersionFile.RepoPropsPath());

    private static string RepoFile(string relative) =>
        Path.Combine(Path.GetDirectoryName(ProductVersionFile.RepoPropsPath())!, relative);

    [Fact]
    public void CliProvider_MatchesProps()
    {
        string expected = Expected();

        string actual = DevCraftCurrentVersionProvider.Get();

        Assert.True(expected == actual,
            $"DevCraftCurrentVersionProvider.Get(): expected '{expected}' (Directory.Build.props), actual '{actual}'.");
    }

    public static TheoryData<string> ShippedAssemblies() => new() { "DevCraft.Cli", "DevCraft.Service", "DevCraft.Core" };

    [Theory]
    [MemberData(nameof(ShippedAssemblies))]
    public void ShippedAssemblyInformationalVersion_MatchesProps(string assemblyName)
    {
        Assembly assembly = assemblyName switch
        {
            "DevCraft.Cli" => typeof(DevCraftCurrentVersionProvider).Assembly,
            "DevCraft.Service" => typeof(ServiceEnvironment).Assembly,
            "DevCraft.Core" => typeof(DevCraftMcpServer).Assembly,
            _ => throw new ArgumentOutOfRangeException(nameof(assemblyName), assemblyName, null),
        };
        string expected = Expected();

        // Compare the full informational string, so a prerelease identifier mismatch fails too.
        string? actual = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        Assert.True(expected == actual,
            $"{assemblyName} AssemblyInformationalVersion: expected '{expected}' (Directory.Build.props), actual '{actual}'.");
    }

    public static TheoryData<string, string> NpmVersionFields() => new()
    {
        { "src/DevCraft.UI/package.json", "version" },
        { "src/DevCraft.UI/package-lock.json", "version" },
        { "src/DevCraft.UI/package-lock.json", "packages[\"\"].version" },
    };

    [Theory]
    [MemberData(nameof(NpmVersionFields))]
    public void NpmMetadata_MatchesProps(string relative, string field)
    {
        string expected = Expected();
        JsonNode root = JsonNode.Parse(File.ReadAllText(RepoFile(relative)))!;

        string? actual = field == "version"
            ? root["version"]?.GetValue<string>()
            : root["packages"]?[""]?["version"]?.GetValue<string>();

        Assert.True(expected == actual,
            $"{relative} {field}: expected '{expected}' (Directory.Build.props), actual '{actual}'. Run 'npm run version:sync' in src/DevCraft.UI.");
    }
}
