using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class DevCraftInstallerTests
{
    [Fact]
    public void InstallCreatesRepositoryConfigureJson()
    {
        using TestDirectory root = new();
        ProjectProfile profile = new(
            "Sample Project",
            "Validate repository configuration.",
            "Sample project description.");

        DevCraftInstaller.Install(root.Path, profile);

        Assert.False(File.Exists(Path.Combine(root.Path, "AGENT.md")));
        string configurePath = Path.Combine(root.Path, ".devcraft", "configure.json");
        string configureJson = File.ReadAllText(configurePath);
        Assert.Contains("\"ProjectKey\"", configureJson);
        Assert.Contains("\"SelectedFeatureStorage\"", configureJson);
        Assert.Contains("\"SelectedFeatureStorage\": null", configureJson);
        Assert.Contains("\"FeaturesIndexPath\"", configureJson);
        Assert.Contains("\"features.json\"", configureJson);
        Assert.DoesNotContain("\"Features\"", configureJson);
        Assert.Contains("\"Sample Project\"", configureJson);
    }

    [Fact]
    public void InstallUsesProfileTemplatesWhenAvailable()
    {
        using TestDirectory root = new();
        using TestDirectory profileRoot = new();
        string profileDirectory = Path.Combine(profileRoot.Path, ".DevCraft");
        string templatesDirectory = Path.Combine(profileDirectory, "templates");
        Directory.CreateDirectory(templatesDirectory);
        File.WriteAllText(
            Path.Combine(templatesDirectory, "README.template.md"),
            """
            # Project Name

            ## Overview

            Describe the project, what it does, and who it serves.
            """);
        File.WriteAllText(
            Path.Combine(templatesDirectory, "DISCOVERY.template.md"),
            """
            # Discovery

            - Core project purpose:
            - Primary problem solved:
            - MVP outcome:
            """);
        ProjectProfile profile = new(
            "Template Project",
            "Build from profile templates.",
            "Project description from profile.");

        DevCraftInstaller.Install(root.Path, profile, profileDirectory);

        string readme = File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md"));
        string discovery = File.ReadAllText(Path.Combine(root.Path, ".devcraft", "DISCOVERY.md"));
        Assert.Contains("# Template Project", readme);
        Assert.Contains("Project description from profile.", readme);
        Assert.Contains("- Core project purpose: Build from profile templates.", discovery);
        Assert.Contains("- Primary problem solved: Project description from profile.", discovery);
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "DESIGN.md")));
    }

    [Fact]
    public void InstallPreservesExistingRootAgentFiles()
    {
        using TestDirectory root = new();
        File.WriteAllText(Path.Combine(root.Path, "AGENT.md"), "existing singular");
        File.WriteAllText(Path.Combine(root.Path, "AGENTS.md"), "existing plural");

        DevCraftInstaller.Install(root.Path);

        Assert.Equal("existing singular", File.ReadAllText(Path.Combine(root.Path, "AGENT.md")));
        Assert.Equal("existing plural", File.ReadAllText(Path.Combine(root.Path, "AGENTS.md")));
        Assert.True(File.Exists(Path.Combine(root.Path, ".devcraft", "AGENT.md")));
    }

    [Fact]
    public void RepairUsesExistingProjectProfileForRestoredFiles()
    {
        using TestDirectory root = new();
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        ProjectDevCraftConfigurationWriter.WriteIfMissing(
            Path.Combine(root.Path, ".devcraft"),
            new ProjectProfile("Recorded Name", "Recorded purpose.", "Recorded description."));

        DevCraftInstaller.Repair(root.Path);

        Assert.Contains("# Recorded Name", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "README.md")));
    }

    [Fact]
    public void RepairPreservesExistingFiles()
    {
        using TestDirectory root = new();
        Directory.CreateDirectory(Path.Combine(root.Path, ".devcraft"));
        File.WriteAllText(Path.Combine(root.Path, ".devcraft", "ARCH.md"), "# Our architecture");

        DevCraftInstallationResult result = DevCraftInstaller.Repair(root.Path);

        Assert.Equal("# Our architecture", File.ReadAllText(Path.Combine(root.Path, ".devcraft", "ARCH.md")));
        Assert.Contains(".devcraft/ARCH.md", result.PreservedPaths);
        Assert.Contains(".devcraft/README.md", result.CreatedPaths);
    }
}
