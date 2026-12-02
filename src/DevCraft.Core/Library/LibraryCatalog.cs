using System.Text.Json;

namespace DevCraft.Core.Library;

/// <summary>One entry of a DevCraft library catalog (<c>catalog.json</c> or the profile <c>configure.json</c>).</summary>
public sealed record LibraryCatalogEntry(string Slug, string Name, string Description, string Path);

/// <summary>
/// The library sections of a DevCraft catalog. Keys and entry fields match case-insensitively, and entries without a
/// name or a path are skipped. <c>Governance</c> is new in 2.0.0-beta.6 (CL-005).
/// </summary>
public sealed record LibraryCatalog(
    IReadOnlyList<LibraryCatalogEntry> Skills,
    IReadOnlyList<LibraryCatalogEntry> Standards,
    IReadOnlyList<LibraryCatalogEntry> Architectures,
    IReadOnlyList<LibraryCatalogEntry> ProjectTypes,
    IReadOnlyList<LibraryCatalogEntry> Governance)
{
    public static LibraryCatalog Read(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        var root = document.RootElement;
        return new LibraryCatalog(
            Entries(root, "Skills"),
            Entries(root, "Standards"),
            Entries(root, "Architectures"),
            Entries(root, "ProjectTypes"),
            Entries(root, "Governance"));
    }

    private static List<LibraryCatalogEntry> Entries(JsonElement root, string key)
    {
        var list = new List<LibraryCatalogEntry>();
        if (root.ValueKind != JsonValueKind.Object || Property(root, key) is not { ValueKind: JsonValueKind.Array } array)
        {
            return list;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = Text(item, "Name");
            var path = Text(item, "Path");
            if (name.Length == 0 || path.Length == 0)
            {
                continue;
            }

            list.Add(new LibraryCatalogEntry(Text(item, "Slug"), name, Text(item, "Description"), path));
        }

        return list;
    }

    private static JsonElement? Property(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static string Text(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString()?.Trim() ?? "" : "";
}
