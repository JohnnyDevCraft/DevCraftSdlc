namespace DevCraft.Core.Domain;

/// <summary>
/// The source ID of a removed Work Item and Project link, so re-adding the same pair reuses it (WI-151 R14). One row per pair;
/// removed with its Work Item or Project.
/// </summary>
public class RemovedWorkItemProjectLink
{
    /// <summary>The removed link's ID, reused by the next link for the same pair.</summary>
    public Guid LinkId { get; set; }

    public Guid WorkItemId { get; set; }

    public Guid ProjectId { get; set; }

    public DateTime RemovedAt { get; set; }
}
