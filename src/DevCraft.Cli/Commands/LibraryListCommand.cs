using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Commands;

/// <summary>
/// <c>devcraft list [category]</c> prints library items from <c>GET /api/library/{kind}</c> (Beta 12 TASK-029, AN-21):
/// skills, standards, architectures, governance and templates (titled Project Types). With no category it prints all
/// five; an unknown category prints today's error.
/// </summary>
public static class LibraryListCommand
{
    private static readonly LibraryCategory Skills = new("skills", "Skills");
    private static readonly LibraryCategory Standards = new("standards", "Standards");
    private static readonly LibraryCategory Architectures = new("architectures", "Architectures");
    private static readonly LibraryCategory Governance = new("governance", "Governance");
    private static readonly LibraryCategory ProjectTypes = new("templates", "Project Types");

    public static readonly IReadOnlyList<LibraryCategory> All = [Skills, Standards, Architectures, Governance, ProjectTypes];

    public static int Run(string? category, IDevCraftApiClient client, TextWriter output, TextWriter error)
    {
        if (Parse(category) is not { } categories)
        {
            error.WriteLine($"Unknown list category: {category}");
            return 2;
        }

        foreach (LibraryCategory item in categories)
        {
            ApiResult<List<LibraryListItem>> rows = client.ListLibraryAsync(item.Kind).GetAwaiter().GetResult();
            if (!rows.IsSuccess)
            {
                error.WriteLine(rows.Message ?? $"The service refused the request ({rows.Kind}).");
                return 1;
            }

            Write(output, item.Title, rows.Value ?? []);
        }

        return 0;
    }

    /// <summary>The categories to print, or null for an unknown one. Accepts the same spellings as before.</summary>
    public static IReadOnlyList<LibraryCategory>? Parse(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? All
            : value.Trim().ToLowerInvariant() switch
            {
                "skill" or "skills" => [Skills],
                "standard" or "standards" => [Standards],
                "architecture" or "architectures" => [Architectures],
                "governance" => [Governance],
                "template" or "templates" or "project-type" or "project-types" or "projects" => [ProjectTypes],
                _ => null,
            };

    private static void Write(TextWriter output, string title, IReadOnlyList<LibraryListItem> rows)
    {
        output.WriteLine(title);
        if (rows.Count == 0)
        {
            output.WriteLine("  None configured.");
            return;
        }

        foreach (LibraryListItem row in rows)
        {
            output.WriteLine(string.IsNullOrWhiteSpace(row.Slug) ? $"  {row.Name}" : $"  {row.Slug}  {row.Name}");
        }
    }
}
