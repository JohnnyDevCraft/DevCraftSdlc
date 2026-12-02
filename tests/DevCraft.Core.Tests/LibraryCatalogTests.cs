using DevCraft.Core.Library;

namespace DevCraft.Core.Tests;

public class LibraryCatalogTests
{
    [Fact]
    public void Read_CaseInsensitiveKeysIncludingGovernance()
    {
        using var directory = new TestDirectory();
        var path = directory.File("catalog.json");
        File.WriteAllText(path, """
            {
              "skills": [ { "slug": "a", "name": "A", "description": "d", "path": "skills/A.md" } ],
              "Standards": [ { "Slug": "b", "Name": "B", "Description": "", "Path": "standards/B.md" } ],
              "ARCHITECTURES": [],
              "ProjectTypes": [ { "Slug": "c", "Name": "C", "Path": "project-types/C.md" } ],
              "Governance": [ { "Slug": "g", "Name": "G", "Path": "governance/G.md" } ],
              "Other": 1
            }
            """);

        var catalog = LibraryCatalog.Read(path);

        Assert.Equal("A", Assert.Single(catalog.Skills).Name);
        Assert.Equal("standards/B.md", Assert.Single(catalog.Standards).Path);
        Assert.Empty(catalog.Architectures);
        Assert.Equal("c", Assert.Single(catalog.ProjectTypes).Slug);
        Assert.Equal("G", Assert.Single(catalog.Governance).Name);
        Assert.Equal("", catalog.ProjectTypes[0].Description);
    }

    [Fact]
    public void Read_SkipsEntriesWithoutNameOrPath()
    {
        using var directory = new TestDirectory();
        var path = directory.File("catalog.json");
        File.WriteAllText(path, """{ "Skills": [ { "Name": "NoPath" }, { "Path": "x.md" }, { "Name": "Ok", "Path": "ok.md" } ] }""");

        Assert.Equal("Ok", Assert.Single(LibraryCatalog.Read(path).Skills).Name);
    }
}
