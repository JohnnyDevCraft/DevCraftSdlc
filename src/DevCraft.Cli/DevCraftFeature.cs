namespace DevCraft.Cli;

// ExternalReference is the work item's web URL; WorkItemId is the tracker-agnostic ID it points to.
// WorkItemTitle is the work item's own title, used for the {Title} token when creating branches.
public sealed record DevCraftFeature(
    string Name,
    string Slug,
    string ShortDescription,
    string FolderName,
    string StorageType,
    string? ExternalReference,
    string Status = "Discovery",
    string? WorkItemId = null,
    string? Branch = null,
    string? WorkItemTitle = null);
