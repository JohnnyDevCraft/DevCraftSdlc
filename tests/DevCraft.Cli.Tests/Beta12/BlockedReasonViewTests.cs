using DevCraft.Cli.Board;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>WI-133 TASK-034: the CLI board row and Feature detail say why a blocked Feature is not moving.</summary>
public sealed class BoardScreenBlockedReasonTests
{
    [Fact]
    public void BlockedFeature_ShowsReason()
    {
        var card = BoardTestData.Card("Login", FeatureStatus.Blocked) with { BlockedReason = BlockedReason.NoBlockedAgent };

        Assert.Contains("[Blocked: no Blocked agent]", BoardScreen.Label(card));
    }

    [Fact]
    public void OpenFeature_ShowsNoReason()
    {
        Assert.DoesNotContain("Blocked:", BoardScreen.Label(BoardTestData.Card("Login")));
    }
}

public sealed class FeatureDetailViewBlockedReasonTests
{
    [Fact]
    public void BlockedFeature_ShowsReasonAndAction()
    {
        var card = BoardTestData.Card("Login", FeatureStatus.Blocked) with { BlockedReason = BlockedReason.LimitReached };

        var text = FeatureDetailView.Render(BoardTestData.Detail(card));

        Assert.Contains("Blocked: resolution limit reached", text);
        Assert.Contains("Next: Answer in the Feature log, then Unblock, or press Run to allow another attempt.", text);
    }
}
