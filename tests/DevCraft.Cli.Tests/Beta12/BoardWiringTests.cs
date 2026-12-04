using DevCraft.Cli.Board;
using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 Package 2: the main menu opens the Board, and other packages open a Feature through the session.</summary>
public sealed class BoardWiringTests
{
    [Fact]
    public void BoardEntryOpensBoardScreen()
    {
        Assert.IsType<BoardScreen>(MainMenuSections.Create()[MainMenu.Board]);
    }

    [Fact]
    public void OpenFeatureShowsFeatureDetail()
    {
        var card = BoardTestData.Card("Wired feature", DevCraft.Core.Domain.FeatureStatus.Implementation);
        var api = new FakeApi().On("GET", $"/api/features/{card.Id}", BoardTestData.Detail(card));
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.Back]);
        var session = CliSessions.Create(api, console);
        MainMenuSections.Wire(session.Screens);

        session.Screens.OpenFeature(session, card.Id);

        Assert.Single(api.Sent("GET", $"/api/features/{card.Id}"));
        Assert.DoesNotContain(PlaceholderSection.Message, console.StatusMessages);
    }
}
