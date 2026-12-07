using DevCraft.Core.Automation;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.BoundedReads;

public class BoundedReadReferenceTests
{
    private static string Reference() => ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token",
    [
        new("GET", FeatureReadRoutes.Pattern(FeatureReadRoutes.LogsTemplate)),
        new("GET", FeatureReadRoutes.Pattern(FeatureReadRoutes.LogSummaryTemplate)),
        new("GET", FeatureReadRoutes.Pattern(FeatureReadRoutes.LogEntryTemplate)),
        new("GET", FeatureReadRoutes.Pattern(FeatureReadRoutes.BootstrapTemplate)),
        new("GET", FeatureReadRoutes.Pattern(FeatureReadRoutes.ResourceTemplate)),
        new("GET", FeatureReadRoutes.Pattern(FeatureReadRoutes.HandoffTemplate)),
    ]);

    [Fact]
    public void TheReferenceListsEveryBoundedRouteWithItsParameters()
    {
        var text = Reference();

        Assert.Contains("| `GET /api/features/{id}/logs` | `limit=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/logs/{logId}` | `offset=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/bootstrap` | `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/resources/{kind}/{resourceId}` | `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/handoff` | `runId=`", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReferenceExplainsContinuationErrorsAndTheBudget()
    {
        var text = Reference();

        foreach (var phrase in new[] { "nextCursor", "nextOffset", "hasMore", "invalid_cursor", "cursor_expired", "before=<logId>", "response_too_large", "40,000", "404" })
        {
            Assert.Contains(phrase, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheReferenceMarksTheContextAsLegacyAndNotesPersonas()
    {
        var text = Reference();

        Assert.Contains("legacy", text, StringComparison.Ordinal);
        Assert.Contains("existing agent personas are left unchanged", text, StringComparison.Ordinal);
    }
}
