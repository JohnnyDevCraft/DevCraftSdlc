using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Library;

/// <summary>The labels and help text of each library kind.</summary>
public static class LibraryKindText
{
    public const string TemplatesHelp = "Templates are project types: Create Project lists them.";

    public static string Plural(LibraryKind kind) => kind switch
    {
        LibraryKind.Skills => "Skills",
        LibraryKind.Standards => "Standards",
        LibraryKind.Architectures => "Architectures",
        LibraryKind.Governance => "Governance",
        LibraryKind.Templates => "Templates",
        _ => kind.ToString(),
    };

    public static string Singular(LibraryKind kind) => kind switch
    {
        LibraryKind.Skills => "skill",
        LibraryKind.Standards => "standard",
        LibraryKind.Architectures => "architecture",
        LibraryKind.Governance => "governance item",
        LibraryKind.Templates => "template (project type)",
        _ => kind.ToString().ToLowerInvariant(),
    };

    public static string? Help(LibraryKind kind) => kind == LibraryKind.Templates ? TemplatesHelp : null;
}
