using System.Text.Json;
using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Tests.Retrieval;

public class CollectionPagerTests
{
    private sealed record Item(string Id, string Preview);

    private static string Serialize(IReadOnlyList<Item> items) => JsonSerializer.Serialize(new { items }, RetrievalJson.Options);

    [Fact]
    public void PageRespectsItemLimitAndBytes()
    {
        var items = Enumerable.Range(0, 500).Select(_ => new Item(Guid.NewGuid().ToString(), string.Concat(Enumerable.Range(0, 6).Select(_ => Guid.NewGuid().ToString("N"))))).ToList();

        var page = CollectionPager.Page(items, Serialize);

        Assert.True(page.Items.Count <= ResponseBudget.MaxPageItems);
        Assert.True(ResponseBudget.McpSize(Serialize(page.Items)) <= ResponseBudget.MaxResultBytes);
        Assert.Equal(500 - page.Items.Count, page.Remaining);
        Assert.True(page.HasMore);
    }

    [Fact]
    public void BytesLimitShrinksPageBelowItemLimit()
    {
        var items = Enumerable.Range(0, 50).Select(i => new Item(i.ToString(), new string('"', 3_000))).ToList();

        var page = CollectionPager.Page(items, Serialize);

        Assert.InRange(page.Items.Count, 1, 49);
        Assert.True(ResponseBudget.McpSize(Serialize(page.Items)) <= ResponseBudget.MaxResultBytes);
    }

    [Fact]
    public void SingleItemLargerThanBudgetIsReferencedNotDropped()
    {
        var items = new List<Item> { new("big", new string('x', 200_000)), new("next", "y") };

        var page = CollectionPager.Page(items, Serialize, shrink: i => i with { Preview = i.Preview[..200] });

        Assert.Single(page.Items);
        Assert.Equal("big", page.Items[0].Id);
        Assert.Equal(200, page.Items[0].Preview.Length);
        Assert.Equal(1, page.Remaining);
    }

    [Fact]
    public void EmptyInputIsEmptyCompletePage()
    {
        var page = CollectionPager.Page(new List<Item>(), Serialize);

        Assert.Empty(page.Items);
        Assert.False(page.HasMore);
    }
}
