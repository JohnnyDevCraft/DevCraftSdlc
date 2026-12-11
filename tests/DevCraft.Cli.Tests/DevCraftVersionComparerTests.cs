using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class DevCraftVersionComparerTests
{
    [Fact]
    public void CompareRepositoryToCurrentTreatsBeta9AsOlderThanBeta10()
    {
        DevCraftVersionComparison comparison = DevCraftVersionComparer.CompareRepositoryToCurrent("1.0.0-beta.9", "1.0.0-beta.10");

        Assert.Equal(DevCraftVersionComparison.Older, comparison);
    }

    [Fact]
    public void CompareRepositoryToCurrentTreatsBeta16AsOlderThanBeta17()
    {
        DevCraftVersionComparison comparison = DevCraftVersionComparer.CompareRepositoryToCurrent("1.0.0-beta.16", "1.0.0-beta.17");

        Assert.Equal(DevCraftVersionComparison.Older, comparison);
    }

    [Fact]
    public void CompareRepositoryToCurrentTreatsMissingVersionAsInvalid()
    {
        DevCraftVersionComparison comparison = DevCraftVersionComparer.CompareRepositoryToCurrent(null, "1.0.0-beta.17");

        Assert.Equal(DevCraftVersionComparison.MissingOrInvalid, comparison);
    }

    /// <summary>TEST-124 (WI-143 R13.1): a release candidate sorts above every beta and below the release.</summary>
    [Theory]
    [InlineData("2.0.0-beta.20", "2.0.0-rc.1", DevCraftVersionComparison.Older)]
    [InlineData("2.0.0-rc.1", "2.0.0-rc.2", DevCraftVersionComparison.Older)]
    [InlineData("2.0.0-rc.1", "2.0.0", DevCraftVersionComparison.Older)]
    [InlineData("2.0.0-rc.1", "2.0.0-beta.20", DevCraftVersionComparison.CurrentOrNewer)]
    [InlineData("2.0.0-rc.1", "2.0.0-rc.1", DevCraftVersionComparison.CurrentOrNewer)]
    public void RcSortsAboveBetaAndBelowRelease(string repository, string current, DevCraftVersionComparison expected)
    {
        Assert.Equal(expected, DevCraftVersionComparer.CompareRepositoryToCurrent(repository, current));
    }
}
