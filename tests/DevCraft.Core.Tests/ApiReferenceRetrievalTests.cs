using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>WI-132 TEST-189 (R4.2, R6.5): the API reference teaches the manifest, retrieval, resolution and continuation.</summary>
public class ApiReferenceRetrievalTests
{
    [Fact]
    public void ReferenceListsNewEndpointsAndParameters()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token",
        [
            new("GET", "/api/features/{id}/context"), new("GET", "/api/features/{id}/context/collections/{name}"),
            new("GET", "/api/features/{id}/resources/{resourceId}"), new("GET", "/api/features/{id}/logs"),
            new("GET", "/api/features/{id}/logs/{logId}"), new("POST", "/api/features/{id}/logs/{logId}/resolve"),
            new("POST", "/api/features/{id}/logs/{logId}/reopen"), new("POST", "/api/runs/{runId}/acknowledge"),
        ]);

        Assert.Contains("| `GET /api/features/{id}/context` | `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/context/collections/{name}` | `cursor=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/resources/{resourceId}` | `offset=`, `revision=`, `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/logs` | `order=`", text, StringComparison.Ordinal);
        Assert.Contains("`iteration=`", text, StringComparison.Ordinal);
        Assert.Contains("`resolution=`", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/features/{id}/logs/{logId}` | `offset=`, `revision=`, `runId=`", text, StringComparison.Ordinal);
        Assert.Contains("Feature Resource Manifest", text, StringComparison.Ordinal);
        Assert.Contains("`continuation`", text, StringComparison.Ordinal);
        Assert.Contains("never build paths", text, StringComparison.Ordinal);
        Assert.Contains("POST /api/features/{id}/logs/{logId}/resolve", text, StringComparison.Ordinal);
        Assert.Contains("POST /api/runs/{runId}/acknowledge", text, StringComparison.Ordinal);
        Assert.Contains("`DocSavedResponse`", text, StringComparison.Ordinal);
    }
}
