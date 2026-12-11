using DevCraft.Cli.Board;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>WI-143 R8.4, A6: the CLI Board card and Feature detail say "Local-only — no PR" as the UI badge does.</summary>
public sealed class LocalOnlyCardTests
{
    [Fact]
    public void BoardBadgeNamesLocalOnlyCardsOnly()
    {
        var local = BoardTestData.Card("Solo", FeatureStatus.Approval) with { LocalOnly = true };
        var remote = BoardTestData.Card("Api", FeatureStatus.Approval);

        Assert.Contains("Local-only — no PR", BoardScreen.Badges(local));
        Assert.DoesNotContain("Local-only — no PR", BoardScreen.Badges(remote));
    }
}
