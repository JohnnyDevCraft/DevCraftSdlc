using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.FeatureReads;

public class LogPreviewTests
{
    [Fact]
    public void APreviewIsAtMostThreeHundredUnits()
    {
        Assert.Equal(LogPreview.MaxLength, LogPreview.Of(new string('a', 1_000)).Length);
    }

    [Fact]
    public void APreviewNeverSplitsASurrogatePair()
    {
        var text = new string('a', 299) + "😀" + "tail";

        var preview = LogPreview.Of(text);

        Assert.Equal(299, preview.Length);
    }
}
