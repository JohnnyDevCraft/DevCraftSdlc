using DevCraft.Cli.Board;
using DevCraft.Cli.Commands;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-022 integration: the feature and list commands read the real service and write no legacy index.</summary>
[Collection("Service")]
public sealed class FeatureCommandIntegrationTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Fact]
    public void NoFeatureIndexWrite()
    {
        using var harness = new CliIntegrationHarness(factory);
        var before = harness.Files();
        var output = new StringWriter();
        var error = new StringWriter();

        Assert.Equal(0, FeatureCliCommand.Run(["list"], harness.Client, output, error));
        Assert.Equal(0, FeatureCliCommand.Run(["new", "Anything"], harness.Client, output, error));
        Assert.Equal(0, LibraryListCommand.Run(null, harness.Client, output, error));

        Assert.Empty(error.ToString());
        Assert.Contains(harness.Recorder.Requests, r => r.Path.StartsWith("/api/board", StringComparison.Ordinal));
        Assert.Contains(harness.Recorder.Requests, r => r.Path == "/api/library/governance");
        Assert.False(File.Exists(Path.Combine(harness.ProfileDirectory, "features", "projects.json")));
        Assert.False(Directory.Exists(Path.Combine(harness.LaunchDirectory, ".devcraft")));
        Assert.Equal(before, harness.Files());
    }
}
