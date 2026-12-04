namespace DevCraft.Cli.Tests;

// The installer copies the repository profile folder into the operator's .DevCraft folder, so these documents are what
// agents read about DevCraft. Since Beta 12 (TEST-069) they describe the service-centred 2.x CLI, and situational
// awareness only through the DevCraft API.
public sealed class ShippedProfileDocsTests
{
    /// <summary>Text from the retired file and MongoDB situational instructions; no shipped doc may contain it.</summary>
    private static readonly string[] RetiredSituationalText =
    [
        "IsCompressed", "log-entries.json", "summaries.json", "people.json", "SituationConnection", "mongosh",
        "MongoDB", "situation/",
    ];

    /// <summary>Menus and actions of the 1.x console app that the 2.x CLI no longer has.</summary>
    private static readonly string[] RetiredCliText =
    [
        "Configure DevCraft", "Configure GIT Tooling", "Change Repository-Level Feature Storage", "profile-only menu",
        "Set Feature to Current Branch", "Clear Feature Branch", "Edit Feature Name", "devcraft merge <",
        "devcraft merge ./", "Import Settings",
    ];

    [Fact]
    public void SystemCentral_DescribesCentralIndexWorkingCopiesAndLocking()
    {
        string text = Read("profile", "feature-storage", "system-central.md");

        Assert.Contains("`working-copies`", text);
        Assert.Contains("`repo-remote`", text);
        Assert.Contains("`work-item-id`", text);
        Assert.Contains("`branch`", text);
        Assert.Contains("projects.json.lock", text);
        Assert.DoesNotContain("## Both Indexes", text);
    }

    [Theory]
    [InlineData("system-central.md")]
    [InlineData("repo-central.md")]
    [InlineData("ado-work-item.md")]
    [InlineData("github-issue.md")]
    [InlineData("jira-work-item.md")]
    public void FeatureStorage_SaysTheCliUsesTheServiceAndTheFilesAreVersion1(string file)
    {
        string text = Read("profile", "feature-storage", file);

        Assert.Contains("DevCraft service", text);
        Assert.Contains("devcraft migrate", text);
        AssertNone(RetiredCliText, text, file);
    }

    [Theory]
    [InlineData("ado-work-item.md")]
    [InlineData("github-issue.md")]
    [InlineData("jira-work-item.md")]
    public void TrackerStorage_UsesProjectsJsonIndex(string file)
    {
        string text = Read("profile", "feature-storage", file);

        Assert.DoesNotContain(".devcraft/features.json", text);
        Assert.Contains("projects.json", text);
    }

    [Fact]
    public void DevCraftRules_ConfigureJsonListsOnlyRepoCentralFeatures()
    {
        Assert.Contains("`Features` lists only repo-central features", Read("profile", "DevCraft.md"));
    }

    [Fact]
    public void DevCraftRules_DescribeTheServiceCentredCli()
    {
        string text = Read("profile", "DevCraft.md");

        Assert.Contains("Board, Work Items, Projects, Repository Groups, Agents, Library, Situational Awareness, DevCraft Settings", text);
        Assert.Contains("requires the DevCraft service", text);
        Assert.Contains("Scope:", text);
        Assert.Contains("Agents > Agent Systems", text);
        AssertNone(RetiredCliText, text, "DevCraft.md");
    }

    [Fact]
    public void DevCraftRules_SituationalGuidanceIsApiOnly()
    {
        string text = Read("profile", "DevCraft.md");

        Assert.Contains("GET /api/people", text);
        Assert.Contains("GET /api/sa-log", text);
        Assert.Contains("GET /api/summaries", text);
        AssertNone(RetiredSituationalText, text, "DevCraft.md");
    }

    [Fact]
    public void ShippedProfileDocs_HaveNoFileOrMongoSituationalInstructions()
    {
        string profile = Path.Combine(RepositoryRoot(), "profile");
        foreach (string file in Directory.EnumerateFiles(profile, "*.md", SearchOption.AllDirectories))
        {
            AssertNone(RetiredSituationalText, File.ReadAllText(file), Path.GetRelativePath(profile, file));
        }
    }

    [Fact]
    public void Initialized_DoesNotCatalogSupportedClients()
    {
        string text = Read("profile", "initialized.md");

        Assert.DoesNotContain("supported terminal clients", text);
        Assert.Contains("DevCraft service", text);
    }

    [Theory]
    [InlineData("Create-Skill.md")]
    [InlineData("Create-Standard.md")]
    [InlineData("Create-Architecture.md")]
    [InlineData("Create-Project-Type.md")]
    [InlineData("DevCraft-Import.md")]
    [InlineData("Create-Library-Installer.md")]
    [InlineData("Update-Library-Catalog.md")]
    public void LibrarySkills_SaveThroughTheLibraryNotTheProfileCatalog(string file)
    {
        string text = Read("profile", "skills", file);

        Assert.Contains("Library", text);
        AssertNone(RetiredCliText, text, file);
        Assert.DoesNotContain("`configure.json` is updated", text);
    }

    [Fact]
    public void Readme_DescribesTheServiceCentredCli()
    {
        string text = Read("README.md");

        Assert.Contains("Board, Work Items, Projects, Repository Groups, Agents, Library, Situational Awareness, DevCraft Settings", text);
        Assert.Contains("The CLI requires the DevCraft service", text);
        Assert.Contains("Scope:", text);
        Assert.Contains("Stop the service before running `devcraft migrate`", text);
        Assert.Contains("`devcraft list`", text);
        Assert.Contains("`devcraft merge`", text);
        AssertNone(RetiredCliText, text, "README.md");
    }

    [Fact]
    public void AgentFiles_DescribeTheServiceCentredCliAndTrackBeta12()
    {
        Assert.Contains("requires the DevCraft service", Read("AGENT.md"));

        string tracking = Read(".devcraft", "AGENT.md");
        Assert.Contains("04823711-b034-44fd-996a-4b0c3bbd9555", tracking);
        Assert.Contains("2.0.0-beta.12", tracking);
    }

    private static void AssertNone(IEnumerable<string> forbidden, string text, string where)
    {
        List<string> found = [.. forbidden.Where(f => text.Contains(f, StringComparison.Ordinal))];
        Assert.True(found.Count == 0, $"{where} still contains: {string.Join(", ", found)}");
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([RepositoryRoot(), .. parts]));

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
