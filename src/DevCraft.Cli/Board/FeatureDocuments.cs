using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>Document types, labels and which ones the operator may edit, as the UI's models.ts defines them.</summary>
public static class FeatureDocuments
{
    /// <summary>The document tabs in the UI's order (<c>FILE_TYPES</c>).</summary>
    public static readonly IReadOnlyList<FileType> Types =
    [
        FileType.WorkItemDossier,
        FileType.PRDossier,
        FileType.Communication,
        FileType.Spec,
        FileType.Research,
        FileType.Tasks,
        FileType.Analysis,
        FileType.Issues,
        FileType.Results,
    ];

    /// <summary>The types the service writes; shown read-only (<c>READ_ONLY_FILE_TYPES</c>).</summary>
    public static readonly IReadOnlyList<FileType> ReadOnly = [FileType.WorkItemDossier, FileType.Attachment];

    public static IReadOnlyList<FileType> Editable { get; } = Types.Where(t => !ReadOnly.Contains(t)).ToList();

    public static string Label(FileType type) => type == FileType.WorkItemDossier ? "Work Item Dossier" : type.ToString();
}
