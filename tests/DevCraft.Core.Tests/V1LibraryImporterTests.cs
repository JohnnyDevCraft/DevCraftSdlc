using DevCraft.Core.Domain;
using DevCraft.Core.Library;

namespace DevCraft.Core.Tests;

public class V1LibraryImporterTests
{
    private static void WriteProfile(TestDirectory directory)
    {
        Directory.CreateDirectory(directory.File("skills"));
        Directory.CreateDirectory(directory.File("standards"));
        Directory.CreateDirectory(directory.File("project-types"));
        File.WriteAllText(directory.File("skills/Review.md"), "# Review");
        File.WriteAllText(directory.File("skills/Dossier.md"), "# Dossier");
        File.WriteAllText(directory.File("standards/CSharp.md"), "# C#");
        File.WriteAllText(directory.File("project-types/Api.md"), "# API project");
        File.WriteAllText(directory.File("configure.json"), """
            {
              "Skills": [
                { "Slug": "review", "Name": "Review", "Description": "", "Path": "skills/Review.md" },
                { "Slug": "dossier", "Name": "Jira WorkItem Dossier", "Description": "", "Path": "skills/Dossier.md" },
                { "Slug": "gone", "Name": "Gone", "Description": "", "Path": "skills/Missing.md" }
              ],
              "Standards": [ { "Slug": "cs", "Name": "C# Standards", "Description": "", "Path": "standards/CSharp.md" } ],
              "Architectures": [],
              "ProjectTypes": [ { "Slug": "api", "Name": "API", "Description": "", "Path": "project-types/Api.md" } ]
            }
            """);
    }

    [Fact]
    public void Import_AddsCatalogItemsWithFileContents()
    {
        using var directory = new TestDirectory();
        WriteProfile(directory);
        using var db = directory.CreateContext();

        var result = new V1LibraryImporter(db).Import(directory.Path);

        Assert.Equal(4, result.Added);
        Assert.Equal("# Review", db.Skills.Single(s => s.Name == "Review").Content);
        Assert.Equal("# Dossier", db.Skills.Single(s => s.Name == "Jira WorkItem Dossier").Content);
        Assert.Equal("# C#", db.Standards.Single().Content);
        Assert.Equal("# API project", db.ProjectTemplates.Single().Content);
        Assert.Contains(result.Errors, e => e.Contains("Missing.md"));
        Assert.Equal(2, result.Kinds.Single(k => k.Kind == "skills").Added);
    }

    [Fact]
    public void Import_Twice_SkipsExistingByName()
    {
        using var directory = new TestDirectory();
        WriteProfile(directory);
        using var db = directory.CreateContext();
        db.Skills.Add(new Skill { Name = "Review", Content = "# Edited in DevCraft 2" });
        db.SaveChanges();

        var first = new V1LibraryImporter(db).Import(directory.Path);
        var second = new V1LibraryImporter(db).Import(directory.Path);

        Assert.Equal(3, first.Added);
        Assert.Equal(1, first.Skipped);
        Assert.Equal(0, second.Added);
        Assert.Equal("# Edited in DevCraft 2", db.Skills.Single(s => s.Name == "Review").Content);
    }

    [Fact]
    public void Import_NoConfigureJson_ReportsError()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        var result = new V1LibraryImporter(db).Import(directory.Path);

        Assert.Equal(0, result.Added);
        Assert.Contains(result.Errors, e => e.Contains("configure.json"));
    }

    [Fact]
    public void ImportChosen_OtherCaseOfSameFolderOnCaseInsensitiveVolume_IsTheSameSource()
    {
        if (OperatingSystem.IsLinux())
        {
            return; // Linux volumes are case-sensitive: the two spellings are two folders.
        }

        using var directory = new TestDirectory();
        WriteProfile(directory);
        using var db = directory.CreateContext();
        var otherCase = Path.Combine(Path.GetDirectoryName(directory.Path)!, Path.GetFileName(directory.Path).ToUpperInvariant());
        var real = V1LibraryImporter.ResolveChosenFolder(directory.Path, out _)!;
        var shouted = V1LibraryImporter.ResolveChosenFolder(otherCase, out _)!;

        new V1LibraryImporter(db).ImportChosen(real);
        var second = new V1LibraryImporter(db).ImportChosen(shouted);

        Assert.Equal(V1LibraryImporter.SourceFor(real), second.Source);
        Assert.Equal(0, second.LocallyModified);
        Assert.Equal(0, second.Added);
    }
}
