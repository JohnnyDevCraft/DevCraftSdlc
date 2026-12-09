using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

[Collection("Console header")]
public sealed class CliLogoRendererTests
{
    // The version the CLI reports (assembly informational version, metadata stripped); these are layout tests.
    private static readonly string ProductVersion = DevCraftCurrentVersionProvider.Get();

    [Fact]
    public void CreateIncludesDevCraftLogoText()
    {
        CliLogo logo = CliLogoRenderer.Create();

        string output = logo.ToPlainText();

        Assert.Contains("_", output);
        Assert.Contains("____", output);
        Assert.NotEmpty(logo.Lines);
    }

    [Fact]
    public void CreateIncludesCopyrightLine()
    {
        CliLogo logo = CliLogoRenderer.Create();

        string output = logo.ToPlainText();

        Assert.Contains("© 2026 Xelseor LLC", output);
    }

    [Fact]
    public void CreateIncludesCreatorCredit()
    {
        CliLogo logo = CliLogoRenderer.Create();

        string output = logo.ToPlainText();

        Assert.Contains("Designed and created by JohnnyDevCraft", output);
    }

    [Fact]
    public void CreateIncludesVersion()
    {
        CliLogo logo = CliLogoRenderer.Create(new CliHeaderContext("~/Source/repos/DevCraft", "master", "+2"));

        string output = logo.ToPlainText();

        Assert.Contains($"Version {ProductVersion} | ~/Source/repos/DevCraft | master +2", output);
        Assert.DoesNotContain("+", logo.VersionLine.Replace("master +2", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void CreateUsesCachedHeaderContext()
    {
        CliHeaderContextCache.SetForTesting(new CliHeaderContext("~/Source/repos/ShipSimV3", "main", "-4"));

        CliLogo logo = CliLogoRenderer.Create();

        Assert.Contains($"Version {ProductVersion} | ~/Source/repos/ShipSimV3 | main -4", logo.VersionLine);
    }

    [Fact]
    public void CreateIncludesBranchWithoutDivergenceWhenNoUpstreamExists()
    {
        CliLogo logo = CliLogoRenderer.Create(new CliHeaderContext("~/Source/repos/DevCraft", "feature/header", null));

        Assert.Equal($"Version {ProductVersion} | ~/Source/repos/DevCraft | feature/header", logo.VersionLine);
    }

    [Fact]
    public void CreateDoesNotIncludeUnrelatedWelcomeContent()
    {
        CliLogo logo = CliLogoRenderer.Create();

        string output = logo.ToPlainText();

        Assert.DoesNotContain("status", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("next action", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dashboard", output, StringComparison.OrdinalIgnoreCase);
    }
}
