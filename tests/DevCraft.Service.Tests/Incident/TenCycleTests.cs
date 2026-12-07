using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Tests.Incident;

/// <summary>Ten review cycles and more than 1 MB of log (WI-8 TEST-904): the handoff and bootstrap stay bounded.</summary>
[Collection("Service")]
public sealed class TenCycleTests : IClassFixture<ServiceFactory>
{
    private const int Padding = 36_000;
    private readonly ServiceFactory _factory;

    public TenCycleTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private long LogUnits(LongHistory history) =>
        history.Scenario.Db(db => db.FeatureLogs.Where(l => l.FeatureId == history.FeatureId).AsEnumerable().Sum(l => (long)(l.Content?.Length ?? 0)));

    [Fact]
    public async Task TheHandoffListsOnlyTheTenthCycle()
    {
        var history = LongHistory.Create(_factory, 10, Padding);
        var mcp = new ServiceMcp(_factory);
        Assert.True(LogUnits(history) > 1_000_000);

        var first = await mcp.Json(FeatureReadRoutes.Handoff(history.FeatureId, history.RunId));
        var items = await mcp.AllItems(FeatureReadRoutes.Handoff(history.FeatureId, history.RunId));

        Assert.True(first["boundaryCertain"]!.GetValue<bool>());
        var (code, security, back) = history.Last;
        var feedback = items.Where(i => i["type"]!.GetValue<string>() != nameof(LogType.Complete));
        Assert.Equal([code, security, back], ServiceMcp.Ids(feedback));
        Assert.All(items.Where(i => i["type"]!.GetValue<string>() == nameof(LogType.Complete)), i =>
        {
            var content = history.Content(i["id"]!.GetValue<Guid>());
            Assert.True(content.StartsWith(FeatureLogMessages.PullRequestPrefix, StringComparison.Ordinal)
                        || content.StartsWith(FeatureLogMessages.ImplementationFinishedPrefix, StringComparison.Ordinal), content);
        });
        mcp.AssertNoToken();
    }

    [Fact]
    public async Task AFirstCycleEntryIsReadableByIdAndByPaging()
    {
        var history = LongHistory.Create(_factory, 10, Padding);
        var mcp = new ServiceMcp(_factory);
        var oldest = history.Cycles[0].Code;

        Assert.Equal(history.Content(oldest), await mcp.ReadAll(FeatureReadRoutes.LogEntry(history.FeatureId, oldest)));
        Assert.Contains(oldest, ServiceMcp.Ids(await mcp.AllItems(FeatureReadRoutes.Logs(history.FeatureId) + "?limit=50")));
        mcp.AssertNoToken();
    }

    /// <summary>
    /// Earlier cycles reach the bootstrap only as the first index page's bounded previews (R4.1), never as content: with
    /// those previews removed, no earlier cycle's text is left.
    /// </summary>
    [Fact]
    public async Task TheBootstrapHoldsNoEarlierReviewText()
    {
        var history = LongHistory.Create(_factory, 10, Padding);
        var mcp = new ServiceMcp(_factory);

        var bootstrap = await mcp.Json(FeatureReadRoutes.Bootstrap(history.FeatureId, history.RunId));

        foreach (var item in bootstrap["logs"]!["items"]!.AsArray())
        {
            Assert.Null(item!["content"]);
            Assert.True(item["preview"]!.GetValue<string>().Length <= LogPreview.MaxLength);
            item.AsObject().Remove("preview");
        }

        var rest = bootstrap.ToJsonString();
        for (var cycle = 1; cycle <= 9; cycle++)
        {
            Assert.DoesNotContain($"Cycle {cycle}:", rest, StringComparison.Ordinal);
        }

        mcp.AssertNoToken();
    }

    [Fact]
    public void TheReturnedImplementationPromptDoesNotGrowWithTheHistory()
    {
        var ten = LongHistory.Create(_factory, 10, Padding);
        var one = LongHistory.Create(_factory, 1, 10);
        var builder = new AgentPromptBuilder(new AutomationOptions { ApiBaseUrl = "http://127.0.0.1:5517", DataFolder = "/data" });

        string Prompt(LongHistory history) => history.Scenario.Db(db =>
            builder.BuildStep(db.Features.Single(f => f.Id == history.FeatureId), new Agent(), db.AgentRuns.Single(r => r.Id == history.RunId), "/r", null));

        var tenPrompt = Prompt(ten);
        Assert.DoesNotContain("Code review: fix the cursor.", tenPrompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Please address both reviews.", tenPrompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Cycle ", tenPrompt, StringComparison.Ordinal);
        Assert.Equal(Prompt(one).Length, tenPrompt.Length);
    }
}
