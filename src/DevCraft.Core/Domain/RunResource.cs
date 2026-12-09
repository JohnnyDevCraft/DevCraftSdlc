namespace DevCraft.Core.Domain;

/// <summary>
/// What one agent run read and acknowledged of a Feature resource at one revision (WI-132 R4.5). Retrieved and
/// acknowledged are separate states; a resource can be acknowledged only after it was retrieved in full.
/// </summary>
public class RunResource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public AgentRun Run { get; set; } = null!;

    /// <summary>The resource ID from the manifest: a row GUID or a composite key such as <c>workitem:{id}:dossier</c>.</summary>
    public string ResourceId { get; set; } = "";

    public string Revision { get; set; } = "";
    public DateTime? RetrievedAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
}
