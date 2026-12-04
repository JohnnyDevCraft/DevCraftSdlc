namespace DevCraft.Core.Api;

/// <summary>How an endpoint is told the operator confirmed (Research Topic 1, F4).</summary>
public enum ConfirmField
{
    /// <summary><c>confirmed</c> in the body: feature complete and move.</summary>
    Confirmed,

    /// <summary><c>confirmed</c> plus <c>expectedFeatureIds</c> in the body: repository reset.</summary>
    ConfirmedWithExpectedFeatureIds,

    /// <summary><c>confirmProjects</c> in the body: work item edit with a project list.</summary>
    ConfirmProjects,

    /// <summary><c>confirm</c> in the body: work item project link add and change.</summary>
    Confirm,

    /// <summary><c>?confirm=true</c>: work item project link removal.</summary>
    QueryConfirm,
}
