using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>
/// The Board's project and work item filter, with the labels stored when they were chosen, so the note still shows the
/// filter when no card matches it (for example once Complete and Canceled are hidden).
/// </summary>
public sealed record BoardFilter(Guid? ProjectId = null, string? ProjectLabel = null, Guid? WorkItemId = null, string? WorkItemLabel = null)
{
    public static BoardFilter None { get; } = new();

    public bool Matches(FeatureCard card) =>
        (ProjectId is null || card.Project.Id == ProjectId) && (WorkItemId is null || card.WorkItem.Id == WorkItemId);

    /// <summary>The note line, or null when no filter is on.</summary>
    public string? Note()
    {
        List<string> parts = [];
        if (ProjectId is not null)
        {
            parts.Add($"project {ProjectLabel}");
        }

        if (WorkItemId is not null)
        {
            parts.Add($"work item {WorkItemLabel}");
        }

        return parts.Count == 0 ? null : $"Filter: {string.Join(", ", parts)} (/ changes it)";
    }
}
