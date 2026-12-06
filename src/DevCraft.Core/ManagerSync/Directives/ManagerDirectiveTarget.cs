using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>The local record a directive acts on: a Work Item or a Feature, by its source id.</summary>
public sealed record ManagerDirectiveTarget(ManagerSyncEntityType Type, Guid Id)
{
    public bool IsFeature => Type == ManagerSyncEntityType.Features;

    /// <summary>"Feature" or "Work Item", for messages.</summary>
    public string Noun => IsFeature ? "Feature" : "Work Item";

    /// <summary>The journal's <c>TargetType</c>: <c>Feature</c> or <c>WorkItem</c>.</summary>
    public string JournalType => IsFeature ? "Feature" : "WorkItem";

    /// <summary>
    /// The target as Manager resolves it: Work Item types name the Work Item, Feature types the Feature, and
    /// ProvideInstructions (or an unknown type) the Feature when it names one, else the Work Item. Null when none is named.
    /// </summary>
    public static ManagerDirectiveTarget? Of(ManagerSyncDirective directive)
    {
        if (ManagerDirectiveTypes.TargetsWorkItem(directive.Type))
        {
            return WorkItem(directive.WorkItemSourceId);
        }

        if (ManagerDirectiveTypes.TargetsFeature(directive.Type))
        {
            return Feature(directive.FeatureSourceId);
        }

        return Feature(directive.FeatureSourceId) ?? WorkItem(directive.WorkItemSourceId);
    }

    private static ManagerDirectiveTarget? WorkItem(Guid? id) => id is { } value ? new(ManagerSyncEntityType.WorkItems, value) : null;

    private static ManagerDirectiveTarget? Feature(Guid? id) => id is { } value ? new(ManagerSyncEntityType.Features, value) : null;
}
