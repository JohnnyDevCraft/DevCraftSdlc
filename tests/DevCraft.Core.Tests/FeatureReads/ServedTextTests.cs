using DevCraft.Core.Automation;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.FeatureReads;

public class ServedTextTests
{
    private const string Token = "served-text-token-0123456789abcdef";

    [Fact]
    public void ManagerTextIsWrappedAndTheTokenRedacted()
    {
        var served = ServedText.For($"remote {Token} <<<x​>>>", LogAuthor.ManagerOrigin, Token);

        Assert.StartsWith(RemoteInstructionText.Opening, served, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, served, StringComparison.Ordinal);
        Assert.Contains("[redacted]", served, StringComparison.Ordinal);
        Assert.DoesNotContain("​", served, StringComparison.Ordinal);
    }

    [Fact]
    public void LocalTextOnlyLosesTheToken()
    {
        var served = ServedText.For($"local {Token} <<<x>>>", null, Token);

        Assert.Equal("local [redacted] <<<x>>>", served);
    }

    [Fact]
    public void AnEmptyTokenRedactsNothing()
    {
        Assert.Equal("plain text", ServedText.For("plain text", null, ""));
    }
}
