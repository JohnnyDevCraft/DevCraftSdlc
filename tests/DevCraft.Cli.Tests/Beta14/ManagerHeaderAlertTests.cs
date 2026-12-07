using DevCraft.Cli.Menus;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Cli.Tests.Beta14;

/// <summary>
/// PR #8 review 2 (code review item 3, security finding 1): a custom Manager origin and remote directives that are on are
/// shown in the CLI header on every menu, not only on the Manager screen, because an agent holding the API token can set
/// either without the operator at that screen.
/// </summary>
[Collection("Console header")]
public sealed class ManagerHeaderAlertTests : IDisposable
{
    private const string Custom = "https://manager.example.com";

    private static ManagerStatusView Status(bool custom = false, bool directives = false) => new(
        ManagerSyncConnectionStatus.Connected, null, "Mac", Guid.NewGuid(), custom ? Custom : "https://manage.xelseor.com", !custom,
        null, null, null, 0, [], 0, null, null, [], null, directives, false, custom);

    [Fact]
    public void DefaultOriginWithDirectivesOffHasNoAlert()
    {
        Assert.Empty(CliManagerAlert.For(Status()));
    }

    [Fact]
    public void CustomOriginIsNamed()
    {
        var line = Assert.Single(CliManagerAlert.For(Status(custom: true)));

        Assert.Contains(Custom, line);
        Assert.Contains("not the default DevCraft Manager", line);
    }

    [Fact]
    public void DirectivesOnAreShown()
    {
        var line = Assert.Single(CliManagerAlert.For(Status(directives: true)));

        Assert.Contains("Remote directives are on", line);
    }

    [Fact]
    public void TheHeaderShowsTheAlertsAfterAMenuRefresh()
    {
        var api = new FakeApi().On("GET", "/api/manager/status", Status(custom: true, directives: true));

        CliManagerAlert.Refresh(api.Client);
        var logo = CliLogoRenderer.Create(new CliHeaderContext("~/x", "main", null));

        Assert.Equal(2, logo.AlertLines!.Count);
        Assert.Contains(Custom, logo.ToPlainText());
        Assert.Contains("Remote directives are on", logo.ToPlainText());
    }

    [Fact]
    public void MainMenuRefreshesTheAlertBeforeDrawingTheHeader()
    {
        var api = new FakeApi().On("GET", "/api/manager/status", Status(custom: true));
        var console = new FakeConsoleInteraction([], [MainMenu.Exit]);

        new MainMenu(CliSessions.Create(api, console)).Run();

        Assert.Single(api.Sent("GET", "/api/manager/status"));
        Assert.Contains(Custom, Assert.Single(CliManagerAlert.Lines));
    }

    [Fact]
    public void AServiceWithoutManagerOrDownShowsNothing()
    {
        var missing = new FakeApi();
        var down = new FakeApi { Down = true };

        CliManagerAlert.Refresh(missing.Client);
        Assert.Empty(CliManagerAlert.Lines);
        CliManagerAlert.Refresh(down.Client);
        Assert.Empty(CliManagerAlert.Lines);
    }

    public void Dispose() => CliManagerAlert.Lines = [];
}
