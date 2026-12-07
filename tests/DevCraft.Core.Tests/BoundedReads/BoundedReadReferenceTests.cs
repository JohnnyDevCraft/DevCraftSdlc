using DevCraft.Core.Automation;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.BoundedReads;

public class BoundedReadReferenceTests
{
    /// <summary>The routes as the running service reports them: with their <c>:guid</c> constraints.</summary>
    private static string Reference() => ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token",
    [
        new("GET", FeatureReadRoutes.Prefix + FeatureReadRoutes.LogsTemplate),
        new("GET", FeatureReadRoutes.Prefix + FeatureReadRoutes.LogSummaryTemplate),
        new("GET", FeatureReadRoutes.Prefix + FeatureReadRoutes.LogEntryTemplate),
        new("GET", FeatureReadRoutes.Prefix + FeatureReadRoutes.BootstrapTemplate),
        new("GET", FeatureReadRoutes.Prefix + FeatureReadRoutes.ResourceTemplate),
        new("GET", FeatureReadRoutes.Prefix + FeatureReadRoutes.HandoffTemplate),
    ]);

    [Fact]
    public void TheReferenceListsEveryBoundedRouteWithItsParameters()
    {
        var text = Reference();

        Assert.Contains("| `GET /api/features/{id:guid}/logs` | `limit=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id:guid}/logs/{logId:guid}` | `offset=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id:guid}/bootstrap` | `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id:guid}/resources/{kind}/{resourceId}` | `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id:guid}/handoff` | `runId=`", text, StringComparison.Ordinal);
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
