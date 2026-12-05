namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// Beta tags publish as prereleases and never take Latest, as governance requires (GOV:36; WI-128 A3, TEST-152).
/// </summary>
public sealed class ReleaseWorkflowTests
{
    private static string Workflow()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        return File.ReadAllText(Path.Combine(root, ".github", "workflows", "release.yml"));
    }

    [Fact]
    public void BetaTagsArePrereleases()
    {
        string workflow = Workflow();

        Assert.DoesNotContain("prerelease: false", workflow);
        Assert.Contains("prerelease: ${{ contains(github.ref_name, '-') }}", workflow);
    }

    [Fact]
    public void PrereleasesNeverTakeLatest()
    {
        string workflow = Workflow();

        Assert.DoesNotContain("make_latest: \"true\"", workflow);
        Assert.Contains("make_latest: ${{ !contains(github.ref_name, '-') }}", workflow);
    }
}
