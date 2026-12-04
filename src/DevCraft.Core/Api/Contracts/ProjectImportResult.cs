namespace DevCraft.Core.Api.Contracts;

/// <summary>The response of <c>POST /api/projects/import-v1</c>: the nine counters, notes and errors the UI shows.</summary>
public sealed record ProjectImportResult(
    string? ProfileFolder,
    int ProjectsAdded,
    int GroupsAdded,
    int ReposAdded,
    int FeaturesAdded,
    int FeaturesSkipped,
    int WorkItemsAdded,
    int DocumentsAdded,
    int AttachmentsAdded,
    int BinaryFilesSkipped,
    List<string>? Notes,
    List<string>? Errors);
