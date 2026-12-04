using DevCraft.Cli.Board;
using DevCraft.Cli.Commands;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-022: <c>devcraft feature</c> and <c>devcraft list</c> read the service (TASK-029, AN-21).</summary>
public sealed class FeatureCommandTests
{
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    [Fact]
    public void ListReadsApi()
    {
        var card = BoardTestData.Card("Login page", FeatureStatus.Implementation, waitingForOperator: true);
        var api = new FakeApi().On("GET", "/api/board", BoardTestData.Board([card]));

        var code = FeatureCliCommand.Run(["list"], api.Client, _out, _error);

        Assert.Equal(0, code);
        Assert.Single(api.Sent("GET", "/api/board"));
        Assert.Contains(BoardScreen.Label(card), _out.ToString());
    }

    [Fact]
    public void ListSaysWhenBoardIsEmpty()
    {
        var api = new FakeApi().On("GET", "/api/board", BoardTestData.Board([]));

        var code = FeatureCliCommand.Run(["list"], api.Client, _out, _error);

        Assert.Equal(0, code);
        Assert.Contains(FeatureCliCommand.NoCards, _out.ToString());
    }

    [Fact]
    public void ListReportsServiceDown()
    {
        var api = new FakeApi { Down = true };

        var code = FeatureCliCommand.Run(["list"], api.Client, _out, _error);

        Assert.Equal(1, code);
        Assert.NotEmpty(_error.ToString());
    }

    [Fact]
    public void NewPointsToWorkItems()
    {
        var api = new FakeApi();

        var code = FeatureCliCommand.Run(["new", "Some", "feature"], api.Client, _out, _error);

        Assert.Equal(0, code);
        Assert.Equal("Create work items from Work Items > Create Work Item (or the UI)", _out.ToString().Trim());
        Assert.Empty(api.Requests);
    }

    [Theory]
    [InlineData("skills", "skills", "Skills")]
    [InlineData("standards", "standards", "Standards")]
    [InlineData("architectures", "architectures", "Architectures")]
    [InlineData("governance", "governance", "Governance")]
    [InlineData("templates", "templates", "Project Types")]
    [InlineData("project-types", "templates", "Project Types")]
    public void ListCommandReadsLibraryByCategory(string category, string kind, string title)
    {
        var api = new FakeApi().On("GET", $"/api/library/{kind}", new[] { new LibraryListItem(Guid.NewGuid(), "Clean Code", "clean-code", null) });

        var code = LibraryListCommand.Run(category, api.Client, _out, _error);

        Assert.Equal(0, code);
        Assert.Equal($"/api/library/{kind}", Assert.Single(api.Requests).Path);
        Assert.Contains(title, _out.ToString());
        Assert.Contains("clean-code", _out.ToString());
        Assert.Contains("Clean Code", _out.ToString());
    }

    [Fact]
    public void ListCommandWithoutCategoryReadsEveryKind()
    {
        var api = new FakeApi().On("GET", "/api/library/*", Array.Empty<LibraryListItem>());

        var code = LibraryListCommand.Run(null, api.Client, _out, _error);

        Assert.Equal(0, code);
        Assert.Equal(
            ["/api/library/skills", "/api/library/standards", "/api/library/architectures", "/api/library/governance", "/api/library/templates"],
            api.Requests.Select(r => r.Path).ToArray());
        Assert.Contains("None configured.", _out.ToString());
    }

    [Fact]
    public void ListCommandUnknownCategoryKeepsTodaysError()
    {
        var api = new FakeApi();

        var code = LibraryListCommand.Run("widgets", api.Client, _out, _error);

        Assert.NotEqual(0, code);
        Assert.Equal("Unknown list category: widgets", _error.ToString().Trim());
        Assert.Empty(api.Requests);
    }
}
