using System.Globalization;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// The relative URLs retrieval responses hand to agents (WI-132 R4.1: follow them, never build paths). A run ID, when
/// the request carried one, is kept on every URL so retrievals are recorded for that run (TASK-160).
/// </summary>
public sealed class RetrievalUrls(Guid featureId, Guid? runId)
{
    public Guid FeatureId => featureId;

    public Guid? RunId => runId;

    public string Manifest => With($"/api/features/{featureId}/context");

    public string LogIndex => With($"/api/features/{featureId}/logs");

    public string Log(Guid logId) => With($"/api/features/{featureId}/logs/{logId}");

    public string LogChunk(Guid logId, int offset, string revision) =>
        With($"/api/features/{featureId}/logs/{logId}?offset={offset.ToString(CultureInfo.InvariantCulture)}&revision={revision}");

    public string Resource(string resourceId) => With($"/api/features/{featureId}/resources/{Uri.EscapeDataString(resourceId)}");

    public string ResourceChunk(string resourceId, int offset, string revision) =>
        With($"/api/features/{featureId}/resources/{Uri.EscapeDataString(resourceId)}?offset={offset.ToString(CultureInfo.InvariantCulture)}&revision={revision}");

    public string Collection(string name, string cursor) =>
        With($"/api/features/{featureId}/context/collections/{name}?cursor={cursor}");

    /// <summary>Adds the run ID to a URL, after any query it already has.</summary>
    public string With(string url) =>
        runId is null ? url : url + (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + $"runId={runId}";
}
