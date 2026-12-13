using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>
/// WI-143 TASK-012, TASK-021, TASK-052, TASK-063: Lock / Unlock Repo Group, the launch endpoint and Merge Locally change
/// what the operator sees or owns, so the generated reference marks them "ask first"; their reads stay free.
/// </summary>
public class ApiReferenceAskFirstTests
{
    private static readonly ApiEndpointInfo[] Endpoints =
    [
        new("POST", "/api/repo-groups/{id:guid}/lock"),
        new("POST", "/api/repo-groups/{id:guid}/unlock"),
        new("POST", "/api/launch"),
        new("POST", "/api/features/{id:guid}/merge-locally"),
        new("POST", "/api/features/{id:guid}/merge-locally/recheck"),
        new("PUT", "/api/projects/{id:guid}/auto-merge"),
        new("PUT", "/api/settings/auto-merge"),
        new("POST", "/api/review-agents"),
        new("PUT", "/api/review-agents/{id:guid}"),
        new("GET", "/api/editors"),
        new("GET", "/api/features/{id:guid}/launch-targets"),
    ];

    [Fact]
    public void NewMutatingEndpointsAreAskFirst()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", Endpoints);

        foreach (var endpoint in Endpoints.Where(e => e.Method != "GET"))
        {
            Assert.Contains($"| `{endpoint.Method} {endpoint.Route}` |  | ask first |", text, StringComparison.Ordinal);
        }

        Assert.Contains("| `GET /api/editors` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id:guid}/launch-targets` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("lock or unlock a Repo Group", text, StringComparison.Ordinal);
        Assert.Contains("merge a Feature locally", text, StringComparison.Ordinal);
        // WI-145 R4: an agent must never turn automatic merge on by itself.
        Assert.Contains("turn automatic merge on or off (`PUT /api/projects/{id}/auto-merge`, `PUT /api/settings/auto-merge`)", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Security Review finding 1: review agents' verdicts now authorize merges, so adding, changing or turning off a reviewer is
    /// ask first and named as a merge gate; reading them stays free.
    /// </summary>
    [Fact]
    public void ChangingAReviewerIsAskFirstBecauseReviewersGateMerges()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token",
            [new("GET", "/api/review-agents"), new("POST", "/api/review-agents"), new("PUT", "/api/review-agents/{id:guid}")]);

        Assert.Contains("| `POST /api/review-agents` |  | ask first |", text, StringComparison.Ordinal);
        Assert.Contains("| `PUT /api/review-agents/{id:guid}` |  | ask first |", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/review-agents` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("add, change, turn off or delete a review agent (`POST /api/review-agents`, `PUT /api/review-agents/{id}`", text, StringComparison.Ordinal);
    }
}
