using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SituationClientTests
{
    [Fact]
    public async Task LogEntryFiltersBecomeQueryParameters()
    {
        var api = new FakeApi().On("GET", "/api/sa-log*", Array.Empty<SALogEntry>());
        var parent = Guid.NewGuid();

        await api.Client.GetLogEntriesAsync(new SituationQuery("stand up", new DateTime(2026, 1, 2), new DateTime(2026, 2, 3), parent));

        Assert.Equal($"/api/sa-log?contains=stand%20up&from=2026-01-02&to=2026-02-03&summaryId={parent}", api.Requests.Single().Path);
    }

    [Fact]
    public async Task SummaryPutSendsContentsAndStoredType()
    {
        var summary = new LogSummary { SummaryType = SummaryType.Month, Contents = "new text" };
        var api = new FakeApi().On("PUT", $"/api/summaries/{summary.Id}", summary);

        await api.Client.UpdateSummaryAsync(summary);

        var body = System.Text.Json.Nodes.JsonNode.Parse(api.Requests.Single().Body!)!;
        Assert.Equal("new text", body["contents"]!.GetValue<string>());
        Assert.Equal("Month", body["summaryType"]!.GetValue<string>());
    }

    [Fact]
    public async Task SummarizeReadsAcceptedAndNothing()
    {
        var runId = Guid.NewGuid();
        var api = new FakeApi().On("POST", "/api/situation/summarize", new { runId, level = "Weekly", sources = 3 }, System.Net.HttpStatusCode.Accepted);

        var result = await api.Client.SummarizeAsync(SummaryType.Weekly);

        Assert.True(result.IsSuccess);
        Assert.Equal(runId, result.Value!.RunId);
        Assert.Equal(3, result.Value.Sources);
        Assert.False(result.Value.Nothing);
    }
}
