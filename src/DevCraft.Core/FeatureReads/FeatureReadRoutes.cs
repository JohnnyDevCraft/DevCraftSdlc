namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The bounded Feature read routes (WI-8 TASK-107): the endpoint templates under <c>/api/features</c> and the paths
/// agents follow. Endpoints, MCP suggestions, prompts, the API reference and the CLI all use these.
/// </summary>
public static class FeatureReadRoutes
{
    public const string Prefix = "/api/features";

    public const string LogsTemplate = "/{id:guid}/logs";
    public const string LogSummaryTemplate = "/{id:guid}/logs/summary";
    public const string LogEntryTemplate = "/{id:guid}/logs/{logId:guid}";
    public const string BootstrapTemplate = "/{id:guid}/bootstrap";
    public const string ResourceTemplate = "/{id:guid}/resources/{kind}/{resourceId}";
    public const string HandoffTemplate = "/{id:guid}/handoff";

    /// <summary>Resource kinds the resource route serves.</summary>
    public static readonly IReadOnlyList<string> ResourceKinds = ["doc", "workitem", "project", "standard", "architecture", "governance", "skill"];

    public static string Logs(Guid featureId) => $"{Prefix}/{featureId}/logs";

    public static string LogSummary(Guid featureId) => $"{Prefix}/{featureId}/logs/summary";

    public static string LogEntry(Guid featureId, Guid logId) => $"{Prefix}/{featureId}/logs/{logId}";

    public static string Bootstrap(Guid featureId, Guid? runId = null) => WithRun($"{Prefix}/{featureId}/bootstrap", runId);

    public static string Resource(Guid featureId, string kind, string resourceId, Guid? runId = null) =>
        WithRun($"{Prefix}/{featureId}/resources/{kind}/{Uri.EscapeDataString(resourceId)}", runId);

    public static string Handoff(Guid featureId, Guid? runId = null) => WithRun($"{Prefix}/{featureId}/handoff", runId);

    /// <summary>Templates with a placeholder Feature ID, for prompts and the API reference.</summary>
    public static string Pattern(string template) => Prefix + template.Replace("{id:guid}", "{id}").Replace("{logId:guid}", "{logId}");

    private static string WithRun(string path, Guid? runId) => runId is { } id ? $"{path}?runId={id}" : path;
}
