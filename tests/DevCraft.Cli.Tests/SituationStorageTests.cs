using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class SituationStorageTests
{
    [Fact]
    public void ProfileConfigurationDefaultsSituationalAwarenessOffFileWeeks()
    {
        using TestDirectory root = new();

        DevCraftProfileConfiguration configuration = ProfileConfigurationReader.Read(root.Path);

        Assert.False(configuration.SituationEnabled);
        Assert.Equal("file", configuration.SituationStorage);
        Assert.Equal("weeks", configuration.SituationScale);
        Assert.Null(configuration.SituationConnection);
    }
}
