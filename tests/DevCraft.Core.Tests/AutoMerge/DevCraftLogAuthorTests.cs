using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.Retrieval;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-111 (WI-145 R38, P9): DevCraft's own merge entries name DevCraft and are not remote input.</summary>
public class DevCraftLogAuthorTests
{
    [Fact]
    public void TheDisplayNameComesFromOneHelper()
    {
        Assert.Equal("DevCraft", LogAuthor.NameOf(LogAuthor.DevCraft.Origin, null, null));
        Assert.Equal("Manager (remote)", LogAuthor.NameOf(LogAuthor.ManagerOrigin, null, null));
        Assert.Equal("Coder", LogAuthor.NameOf(null, "Coder", null));
        Assert.Equal("Style", LogAuthor.NameOf(null, null, "Style"));
        Assert.Equal("Operator", LogAuthor.NameOf(null, null, null));
    }

    [Fact]
    public void ItIsNotRemoteInputAndTheManagerStillReadsOperator()
    {
        Assert.False(LogText.IsRemote(LogAuthor.DevCraftOrigin));
        Assert.Equal("Operator", ManagerSyncMapper.AuthorType(new FeatureLog { Origin = LogAuthor.DevCraftOrigin }));
    }
}
