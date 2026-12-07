namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>The ten directive types Manager queues (Manager's <c>DirectiveType</c>, R27). Anything else is rejected.</summary>
public static class ManagerDirectiveTypes
{
    public const string MarkWorkItemReady = "MarkWorkItemReady";
    public const string RerunWorkItemInit = "RerunWorkItemInit";
    public const string DismissWorkItemError = "DismissWorkItemError";
    public const string RunFeature = "RunFeature";
    public const string MoveFeature = "MoveFeature";
    public const string UnblockFeature = "UnblockFeature";
    public const string ReturnFeature = "ReturnFeature";
    public const string CompleteFeature = "CompleteFeature";
    public const string AddFeatureComment = "AddFeatureComment";
    public const string ProvideInstructions = "ProvideInstructions";

    private static readonly HashSet<string> WorkItemTypes = [MarkWorkItemReady, RerunWorkItemInit, DismissWorkItemError];

    private static readonly HashSet<string> FeatureTypes =
        [RunFeature, MoveFeature, UnblockFeature, ReturnFeature, CompleteFeature, AddFeatureComment];

    /// <summary>True for one of the ten types, compared exactly as Manager sends them.</summary>
    public static bool IsKnown(string type) => WorkItemTypes.Contains(type) || FeatureTypes.Contains(type) || type == ProvideInstructions;

    /// <summary>True when the type acts on a Work Item.</summary>
    public static bool TargetsWorkItem(string type) => WorkItemTypes.Contains(type);

    /// <summary>True when the type acts on a Feature.</summary>
    public static bool TargetsFeature(string type) => FeatureTypes.Contains(type);
}
