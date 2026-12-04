namespace DevCraft.Core.Api.Contracts;

/// <summary>The route segment of each <see cref="LibraryKind"/>.</summary>
public static class LibraryKindRoutes
{
    public static readonly IReadOnlyList<LibraryKind> All =
        [LibraryKind.Skills, LibraryKind.Standards, LibraryKind.Architectures, LibraryKind.Governance, LibraryKind.Templates];

    public static string Route(this LibraryKind kind) => kind switch
    {
        LibraryKind.Skills => "skills",
        LibraryKind.Standards => "standards",
        LibraryKind.Architectures => "architectures",
        LibraryKind.Governance => "governance",
        LibraryKind.Templates => "templates",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
