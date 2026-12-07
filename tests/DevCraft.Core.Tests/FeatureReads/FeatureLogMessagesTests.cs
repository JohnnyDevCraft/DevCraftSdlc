using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.FeatureReads;

/// <summary>The fixed log texts the handoff recognizes stay character-for-character what the writers always logged.</summary>
public class FeatureLogMessagesTests
{
    [Fact]
    public void TheConstantsMatchTheHistoricalText()
    {
        Assert.Equal("Implementation finished. Pull request title: ", FeatureLogMessages.ImplementationFinishedPrefix);
        Assert.Equal("Pull request: ", FeatureLogMessages.PullRequestPrefix);
        Assert.Equal("Moved from Implementation to ", FeatureLogMessages.ManualMovePrefix);
        Assert.Equal(" run started.", FeatureLogMessages.RunStartedSuffix);
        Assert.Equal("A late report from the ", FeatureLogMessages.LateReportPrefix);
        Assert.Equal("Canceled by the operator.", FeatureLogMessages.CanceledMessage);
    }

    [Fact]
    public void NoWriterKeepsALiteralCopyOfAPrefix()
    {
        var source = FindSourceFolder();
        var literals = new[] { "\"Implementation finished.", "\"Pull request: {", "\"Moved from Implementation to {", " run started.\"", "\"A late report from the {", "\"Canceled by the operator.\"" };

        var offenders = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.EndsWith("FeatureLogMessages.cs"))
            .SelectMany(f => literals.Where(l => File.ReadAllText(f).Contains(l, StringComparison.Ordinal)).Select(l => $"{f}: {l}"))
            .ToList();

        Assert.Empty(offenders);
    }

    private static string FindSourceFolder()
    {
        var folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "src", "DevCraft.Core")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return Path.Combine(folder, "src", "DevCraft.Core");
    }
}
