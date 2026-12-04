using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Library;

public enum LibraryImportOutcome
{
    Added,
    Updated,
    Unchanged,
    LocallyModified,
    Failed,
}

public sealed record LibraryImportItem(string Kind, string Name, string Slug, LibraryImportOutcome Outcome, string? Reason = null);

public sealed record LibraryImportKind(string Kind, int Added, int Updated, int Unchanged, int LocallyModified, int Failed);

/// <summary>What one library import did, item by item (R3.5).</summary>
public sealed class LibraryImportReport
{
    public string Source { get; init; } = "";
    public string Folder { get; init; } = "";

    /// <summary>True when the folder had a catalog; false when the five library folders were scanned (CL-005).</summary>
    public bool FromCatalog { get; set; }

    public List<LibraryImportItem> Items { get; } = [];

    public int Added => Count(LibraryImportOutcome.Added);
    public int Updated => Count(LibraryImportOutcome.Updated);
    public int Unchanged => Count(LibraryImportOutcome.Unchanged);
    public int LocallyModified => Count(LibraryImportOutcome.LocallyModified);
    public int Failed => Count(LibraryImportOutcome.Failed);

    public IReadOnlyList<LibraryImportKind> Kinds => LibraryCatalogImporter.KindNames
        .Select(kind =>
        {
            var items = Items.Where(i => i.Kind == kind).ToList();
            int Of(LibraryImportOutcome outcome) => items.Count(i => i.Outcome == outcome);
            return new LibraryImportKind(kind, Of(LibraryImportOutcome.Added), Of(LibraryImportOutcome.Updated), Of(LibraryImportOutcome.Unchanged),
                Of(LibraryImportOutcome.LocallyModified), Of(LibraryImportOutcome.Failed));
        })
        .ToList();

    public string Summary() =>
        $"{Added} added, {Updated} updated, {Unchanged} unchanged, {LocallyModified} locally modified, {Failed} failed";

    private int Count(LibraryImportOutcome outcome) => Items.Count(i => i.Outcome == outcome);
}

/// <summary>
/// Imports a DevCraft library folder (a GitHub clone or the bundled profile) into the database (R3, R8). It reads
/// <c>catalog.json</c> (or the profile's <c>configure.json</c>) and otherwise scans <c>skills/</c>, <c>standards/</c>,
/// <c>architectures/</c>, <c>project-types/</c> and <c>governance/</c> for Markdown. Only Markdown content is read; no
/// file in the folder is ever executed (R3.6). Items edited locally are never overwritten (CL-006, ANALYSIS-005).
/// </summary>
public sealed partial class LibraryCatalogImporter(DevCraftDbContext db)
{
    public static readonly string[] CatalogFiles = ["catalog.json", "configure.json"];

    public static readonly string[] KindNames = ["skills", "standards", "architectures", "templates", "governance"];

    private static readonly (string Kind, string Folder)[] Folders =
    [
        ("skills", "skills"),
        ("standards", "standards"),
        ("architectures", "architectures"),
        ("templates", "project-types"),
        ("governance", "governance"),
    ];

    /// <summary>The subfolders a chosen-folder import may read (AN-28): the five library folders and the profile's templates.</summary>
    public static readonly string[] LibraryFolders = ["skills", "standards", "architectures", "project-types", "governance", "templates"];

    public LibraryImportReport Import(string folder, string source) => Import(folder, source, confined: false);

    /// <summary>
    /// Imports <paramref name="folder"/>. When <paramref name="confined"/> is true (a folder an API caller chose, AN-28),
    /// only files under <see cref="LibraryFolders"/> are read, and a file or folder whose symlink leads outside the
    /// library folder is reported as failed and never read.
    /// </summary>
    public LibraryImportReport Import(string folder, string source, bool confined)
    {
        var report = new LibraryImportReport { Source = source, Folder = folder };
        var root = Path.GetFullPath(folder);
        var realRoot = confined ? Scope.PathCanonicalizer.Canonicalize(root) : root;
        var catalogPath = CatalogFiles.Select(name => Path.Combine(root, name)).FirstOrDefault(File.Exists);
        var entries = catalogPath is null ? Scan(root) : FromCatalog(LibraryCatalog.Read(catalogPath));
        report.FromCatalog = catalogPath is not null;

        foreach (var (kind, entry) in entries)
        {
            var slug = string.IsNullOrWhiteSpace(entry.Slug) ? Slugify(entry.Name) : entry.Slug.Trim();
            var path = Path.GetFullPath(Path.Combine(root, entry.Path));
            if (!IsInside(root, path))
            {
                report.Items.Add(new LibraryImportItem(kind, entry.Name, slug, LibraryImportOutcome.Failed, $"{entry.Path} is outside the library folder."));
                continue;
            }

            if (confined && ConfinementProblem(root, realRoot, path, entry.Path) is { } problem)
            {
                report.Items.Add(new LibraryImportItem(kind, entry.Name, slug, LibraryImportOutcome.Failed, problem));
                continue;
            }

            if (!File.Exists(path))
            {
                report.Items.Add(new LibraryImportItem(kind, entry.Name, slug, LibraryImportOutcome.Failed, $"file {entry.Path} not found."));
                continue;
            }

            var content = File.ReadAllText(path);
            var (outcome, reason) = kind switch
            {
                "skills" => Apply(db.Skills, entry.Name, slug, source, content),
                "standards" => Apply(db.Standards, entry.Name, slug, source, content),
                "architectures" => Apply(db.Architectures, entry.Name, slug, source, content),
                "templates" => Apply(db.ProjectTemplates, entry.Name, slug, source, content),
                _ => Apply(db.Governance, entry.Name, slug, source, content),
            };
            report.Items.Add(new LibraryImportItem(kind, entry.Name, slug, outcome, reason));
        }

        db.SaveChanges();
        return report;
    }

    /// <summary>SHA-256 of the content, lowercase hex.</summary>
    public static string Hash(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    /// <summary>Hash of the catalog and every Markdown file it would import, for the bundled-library marker (R8.2).</summary>
    public static string? ContentHash(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return null;
        }

        var root = Path.GetFullPath(folder);
        var files = new SortedSet<string>(StringComparer.Ordinal);
        var catalogPath = CatalogFiles.Select(name => Path.Combine(root, name)).FirstOrDefault(File.Exists);
        IEnumerable<(string Kind, LibraryCatalogEntry Entry)> entries;
        if (catalogPath is null)
        {
            entries = Scan(root);
        }
        else
        {
            files.Add(catalogPath);
            try
            {
                entries = FromCatalog(LibraryCatalog.Read(catalogPath));
            }
            catch (System.Text.Json.JsonException)
            {
                entries = [];
            }
        }

        foreach (var (_, entry) in entries)
        {
            var path = Path.GetFullPath(Path.Combine(root, entry.Path));
            if (IsInside(root, path) && File.Exists(path))
            {
                files.Add(path);
            }
        }

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            sha.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root, file).Replace('\\', '/') + "\n"));
            sha.AppendData(File.ReadAllBytes(file));
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static (LibraryImportOutcome, string?) Apply<T>(DbSet<T> set, string name, string slug, string source, string content)
        where T : LibraryItem, new()
    {
        var hash = Hash(content);
        var all = set.AsEnumerable().Concat(set.Local.Where(l => set.Entry(l).State == EntityState.Added)).Distinct().ToList();
        var item = all.FirstOrDefault(i => i.Source == source && string.Equals(i.Slug, slug, StringComparison.OrdinalIgnoreCase))
                   ?? all.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            set.Add(new T { Name = name, Content = content, Slug = slug, Source = source, ImportedHash = hash });
            return (LibraryImportOutcome.Added, null);
        }

        if (item.Source is not null && item.Source != source)
        {
            return (LibraryImportOutcome.LocallyModified, $"an item named '{item.Name}' already comes from {item.Source}.");
        }

        if (item.ImportedHash is null)
        {
            // Entered by hand or imported before source tracking (ANALYSIS-005): adopt it only when it is identical.
            if (item.Content != content)
            {
                return (LibraryImportOutcome.LocallyModified, "an item with this name exists and its content differs.");
            }

            Track(item, slug, source, hash);
            return (LibraryImportOutcome.Unchanged, null);
        }

        if (Hash(item.Content) != item.ImportedHash)
        {
            return (LibraryImportOutcome.LocallyModified, "edited in DevCraft since the last import.");
        }

        if (item.ImportedHash == hash)
        {
            Track(item, slug, source, hash);
            return (LibraryImportOutcome.Unchanged, null);
        }

        item.Content = content;
        Track(item, slug, source, hash);
        return (LibraryImportOutcome.Updated, null);
    }

    private static void Track(LibraryItem item, string slug, string source, string hash)
    {
        item.Slug = slug;
        item.Source = source;
        item.ImportedHash = hash;
    }

    private static IEnumerable<(string Kind, LibraryCatalogEntry Entry)> FromCatalog(LibraryCatalog catalog) =>
        catalog.Skills.Select(e => ("skills", e))
            .Concat(catalog.Standards.Select(e => ("standards", e)))
            .Concat(catalog.Architectures.Select(e => ("architectures", e)))
            .Concat(catalog.ProjectTypes.Select(e => ("templates", e)))
            .Concat(catalog.Governance.Select(e => ("governance", e)))
            .ToList();

    private static List<(string Kind, LibraryCatalogEntry Entry)> Scan(string root)
    {
        var entries = new List<(string, LibraryCatalogEntry)>();
        foreach (var (kind, folder) in Folders)
        {
            var path = Path.Combine(root, folder);
            if (!Directory.Exists(path))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(path, "*.md", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal))
            {
                var name = FirstHeading(file) ?? Path.GetFileNameWithoutExtension(file);
                entries.Add((kind, new LibraryCatalogEntry(Slugify(name), name, "", Path.GetRelativePath(root, file))));
            }
        }

        return entries;
    }

    private static string? FirstHeading(string file)
    {
        foreach (var line in File.ReadLines(file))
        {
            var match = HeadingPattern().Match(line);
            if (match.Success)
            {
                return match.Groups[1].Value.Trim();
            }
        }

        return null;
    }

    public static string Slugify(string name)
    {
        var slug = NonSlugPattern().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');
        return slug.Length == 0 ? "item" : slug;
    }

    /// <summary>Why a confined import must not read <paramref name="path"/>, or null when it may.</summary>
    private static string? ConfinementProblem(string root, string realRoot, string path, string relative)
    {
        var first = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        if (!LibraryFolders.Contains(first, StringComparer.OrdinalIgnoreCase))
        {
            return $"{relative} is not in a library folder ({string.Join(", ", LibraryFolders)}).";
        }

        // Folders on the way are resolved by the canonicalizer; the file itself may be a link too.
        var real = Scope.PathCanonicalizer.Canonicalize(path);
        try
        {
            if (new FileInfo(real).ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                real = Scope.PathCanonicalizer.Canonicalize(target.FullName);
            }
        }
        catch (IOException exception)
        {
            return $"{relative} could not be resolved: {exception.Message}";
        }

        return IsInside(realRoot, real) ? null : $"{relative} links outside the library folder and was not read.";
    }

    private static bool IsInside(string root, string path)
    {
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^#\s+(.+)$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlugPattern();
}
