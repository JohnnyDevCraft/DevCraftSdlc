using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Tests.Retrieval;

public class ContentRevisionTests
{
    [Fact]
    public void SameTextSameRevision_DifferentTextDifferentRevision()
    {
        Assert.Equal(ContentRevision.Of("hello world"), ContentRevision.Of("hello world"));
        Assert.NotEqual(ContentRevision.Of("hello world"), ContentRevision.Of("hello worle"));
        Assert.Equal(16, ContentRevision.Of("x").Length);
    }
}
