using DevCraft.Core.Domain;
using DevCraft.Core.Library;
using DevCraft.Core.Logging;

namespace DevCraft.Core.Tests;

public class LibraryCatalogImporterTests
{
    private const string Source = "github.com/acme/library";

    private static void Write(TestDirectory directory, string relative, string content)
    {
        var path = directory.File(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static void WriteCatalogRepo(TestDirectory directory)
    {
        Write(directory, "skills/review.md", "# Review skill");
        Write(directory, "standards/csharp.md", "# C# standards");
        Write(directory, "architectures/clean.md", "# Clean architecture");
        Write(directory, "project-types/api.md", "# API project");
        Write(directory, "governance/security.md", "# Security policy");
        Write(directory, "install.sh", "touch " + directory.File("ran-script"));
        Write(directory, "catalog.json", """
            {
              "Skills": [ { "Slug": "review", "Name": "Review", "Description": "", "Path": "skills/review.md" } ],
              "Standards": [ { "Slug": "csharp", "Name": "C# Standards", "Path": "standards/csharp.md" } ],
              "Architectures": [ { "Slug": "clean", "Name": "Clean", "Path": "architectures/clean.md" } ],
              "ProjectTypes": [ { "Slug": "api", "Name": "API", "Path": "project-types/api.md" } ],
              "Governance": [ { "Slug": "security", "Name": "Security", "Path": "governance/security.md" } ],
            }
            """);
    }

    [Fact]
    public void Import_Catalog_AddsAllKindsIncludingGovernance()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal(5, report.Added);
        var skill = db.Skills.Single();
        Assert.Equal(("Review", "review", Source), (skill.Name, skill.Slug, skill.Source));
        Assert.Equal(LibraryCatalogImporter.Hash("# Review skill"), skill.ImportedHash);
        Assert.Equal("# Security policy", db.Governance.Single().Content);
        Assert.Equal("# API project", db.ProjectTemplates.Single().Content);
        Assert.Equal(["architectures", "governance", "skills", "standards", "templates"], report.Kinds.Select(k => k.Kind).Order());
    }

    [Fact]
    public void Import_NoCatalog_FallsBackToFolders_UsesFirstHeading()
    {
        using var directory = new TestDirectory();
        Write(directory, "standards/naming.md", "Intro line\n\n# Naming Rules\n\nBody");
        Write(directory, "architectures/no-heading.md", "Just text");
        Write(directory, "standards/notes.txt", "ignored");
        using var db = directory.CreateContext();

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal(2, report.Added);
        var standard = db.Standards.Single();
        Assert.Equal(("Naming Rules", "naming-rules"), (standard.Name, standard.Slug));
        Assert.Equal("no-heading", db.Architectures.Single().Name);
    }

    [Fact]
    public void Import_Again_Unchanged_ReportsUnchanged()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();
        new LibraryCatalogImporter(db).Import(directory.Path, Source);

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal(0, report.Added);
        Assert.Equal(5, report.Unchanged);
        Assert.Equal(5, db.Skills.Count() + db.Standards.Count() + db.Architectures.Count() + db.ProjectTemplates.Count() + db.Governance.Count());
    }

    [Fact]
    public void Import_UpstreamChanged_UneditedItem_IsUpdated()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();
        new LibraryCatalogImporter(db).Import(directory.Path, Source);
        Write(directory, "skills/review.md", "# Review skill v2");

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal(1, report.Updated);
        Assert.Equal("# Review skill v2", db.Skills.Single().Content);
        Assert.Equal(LibraryCatalogImporter.Hash("# Review skill v2"), db.Skills.Single().ImportedHash);
    }

    [Fact]
    public void Import_LocallyEdited_IsSkippedAsLocallyModified()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();
        new LibraryCatalogImporter(db).Import(directory.Path, Source);
        db.Skills.Single().Content = "# My own review skill";
        db.SaveChanges();
        Write(directory, "skills/review.md", "# Review skill v2");

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal(1, report.LocallyModified);
        Assert.Equal("# My own review skill", db.Skills.Single().Content);
        Assert.Contains(report.Items, i => i.Name == "Review" && i.Outcome == LibraryImportOutcome.LocallyModified);
    }

    [Fact]
    public void Import_LegacyItemIdenticalContent_IsAdoptedAsUnchanged()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();
        db.Skills.Add(new Skill { Name = "Review", Content = "# Review skill" });
        db.SaveChanges();

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Contains(report.Items, i => i.Name == "Review" && i.Outcome == LibraryImportOutcome.Unchanged);
        var skill = db.Skills.Single();
        Assert.Equal((Source, "review"), (skill.Source, skill.Slug));
        Assert.NotNull(skill.ImportedHash);
    }

    [Fact]
    public void Import_LegacyItemDifferentContent_IsSkippedAsLocallyModified()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();
        db.Skills.Add(new Skill { Name = "Review", Content = "# Edited by hand" });
        db.SaveChanges();

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Contains(report.Items, i => i.Name == "Review" && i.Outcome == LibraryImportOutcome.LocallyModified);
        var skill = db.Skills.Single();
        Assert.Equal("# Edited by hand", skill.Content);
        Assert.Null(skill.ImportedHash);
    }

    [Fact]
    public void Import_MissingReferencedFile_ReportsFailed()
    {
        using var directory = new TestDirectory();
        Write(directory, "catalog.json", """{ "Standards": [ { "Slug": "gone", "Name": "Gone", "Path": "standards/gone.md" } ] }""");
        using var db = directory.CreateContext();

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal(1, report.Failed);
        Assert.Contains(report.Items, i => i.Outcome == LibraryImportOutcome.Failed && i.Reason!.Contains("standards/gone.md"));
    }

    [Fact]
    public void Import_PathOutsideFolder_ReportsFailed()
    {
        using var directory = new TestDirectory();
        Write(directory, "repo/catalog.json", """{ "Standards": [ { "Slug": "x", "Name": "X", "Path": "../secret.md" } ] }""");
        Write(directory, "secret.md", "# secret");
        using var db = directory.CreateContext();

        var report = new LibraryCatalogImporter(db).Import(directory.File("repo"), Source);

        Assert.Equal(1, report.Failed);
        Assert.Empty(db.Standards);
    }

    [Fact]
    public void Import_IgnoresScripts()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();

        new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.False(File.Exists(directory.File("ran-script")));
        Assert.DoesNotContain(db.Standards, s => s.Content.Contains("touch"));
    }

    [Fact]
    public void Import_SameNameFromAnotherSource_IsNotOverwritten()
    {
        using var directory = new TestDirectory();
        WriteCatalogRepo(directory);
        using var db = directory.CreateContext();
        db.Skills.Add(new Skill { Name = "Review", Content = "# Other", Slug = "review", Source = "bundled", ImportedHash = LibraryCatalogImporter.Hash("# Other") });
        db.SaveChanges();

        var report = new LibraryCatalogImporter(db).Import(directory.Path, Source);

        Assert.Equal("# Other", db.Skills.Single().Content);
        Assert.Contains(report.Items, i => i.Name == "Review" && i.Outcome == LibraryImportOutcome.LocallyModified && i.Reason!.Contains("bundled"));
    }
}

public class GitHubLibraryFetcherTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("https://github.com/only-owner")]
    [InlineData("https://github.com/o/r; rm -rf ~")]
    [InlineData("https://github.com/o/r/extra/path")]
    public async Task Fetch_InvalidUrl_Rejected(string url)
    {
        var shell = new FakeShellRunner();

        var result = await new GitHubLibraryFetcher(shell).WithRepoAsync(url, _ => 1);

        Assert.False(result.Ok);
        Assert.Empty(shell.Calls);
    }

    [Theory]
    [InlineData("https://gitlab.com/o/r.git")]
    [InlineData("https://github.com.evil.test/o/r")]
    [InlineData("http://github.com/o/r")]
    public async Task Fetch_NonGitHubHost_Rejected(string url)
    {
        var shell = new FakeShellRunner();

        var result = await new GitHubLibraryFetcher(shell).WithRepoAsync(url, _ => 1);

        Assert.False(result.Ok);
        Assert.Empty(shell.Calls);
    }

    [Theory]
    [InlineData("https://github.com/JohnnyDevCraft/DevCraft.DotNet.git")]
    [InlineData("https://github.com/JohnnyDevCraft/DevCraft.DotNet")]
    [InlineData("git@github.com:JohnnyDevCraft/DevCraft.DotNet.git")]
    [InlineData("ssh://git@github.com/JohnnyDevCraft/DevCraft.DotNet.git")]
    public void Validate_AcceptsGitHubForms(string url)
    {
        Assert.Equal("github.com/JohnnyDevCraft/DevCraft.DotNet", GitHubLibraryFetcher.Validate(url, out var error));
        Assert.Null(error);
    }

    [Fact]
    public async Task Fetch_ClonesShallow_RunsAction_AndDeletesTempFolder()
    {
        using var directory = new TestDirectory();
        var shell = new FakeShellRunner();
        string? seen = null;

        var result = await new GitHubLibraryFetcher(shell, directory.Path).WithRepoAsync("https://github.com/o/r", folder =>
        {
            seen = folder;
            return 42;
        });

        Assert.True(result.Ok);
        Assert.Equal(42, result.Value);
        var call = Assert.Single(shell.Calls);
        Assert.StartsWith("git clone --depth 1 -- 'https://github.com/o/r' ", call.Command);
        Assert.NotNull(seen);
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    [Fact]
    public async Task Fetch_CloneFails_ReturnsGitError()
    {
        using var directory = new TestDirectory();
        var shell = new FakeShellRunner();
        shell.Enqueue(128, "", "fatal: repository 'https://github.com/o/r/' not found");
        var ran = false;

        var result = await new GitHubLibraryFetcher(shell, directory.Path).WithRepoAsync("https://github.com/o/r", _ => ran = true);

        Assert.False(result.Ok);
        Assert.Contains("not found", result.Error);
        Assert.False(ran);
        Assert.Empty(Directory.GetDirectories(directory.Path));
    }

    [Fact]
    public async Task Fetch_ActionThrows_StillDeletesTempFolder()
    {
        using var directory = new TestDirectory();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GitHubLibraryFetcher(new FakeShellRunner(), directory.Path).WithRepoAsync<int>("https://github.com/o/r", _ => throw new InvalidOperationException()));

        Assert.Empty(Directory.GetDirectories(directory.Path));
    }
}

public class BundledLibraryImportTests
{
    private static void WriteProfile(TestDirectory directory, string content = "# Review")
    {
        Directory.CreateDirectory(directory.File("profile/skills"));
        File.WriteAllText(directory.File("profile/skills/Review.md"), content);
        File.WriteAllText(directory.File("profile/configure.json"), """{ "Skills": [ { "Slug": "review", "Name": "Review", "Path": "skills/Review.md" } ] }""");
    }

    [Fact]
    public void LibraryMarkerChanged_ImportsBundled_AndStoresMarker()
    {
        using var directory = new TestDirectory();
        WriteProfile(directory);
        using var db = directory.CreateContext();
        var log = new RecordingServiceLog();

        var report = BundledLibraryImport.Run(db, directory.File("profile"), "2.0.0-beta.6", log);

        Assert.NotNull(report);
        Assert.Equal("bundled", db.Skills.Single().Source);
        Assert.StartsWith("2.0.0-beta.6|", db.SchemaInfo.Single().LibraryMarker);
        Assert.Contains(log.Entries, e => e.Category == "Library" && e.Message.Contains("1 added"));
    }

    [Fact]
    public void LibraryMarkerSame_DoesNotImport()
    {
        using var directory = new TestDirectory();
        WriteProfile(directory);
        using var db = directory.CreateContext();
        BundledLibraryImport.Run(db, directory.File("profile"), "2.0.0-beta.6", new RecordingServiceLog());
        db.Skills.Single().Content = "# Edited";
        db.SaveChanges();

        var report = BundledLibraryImport.Run(db, directory.File("profile"), "2.0.0-beta.6", new RecordingServiceLog());

        Assert.Null(report);
    }

    [Fact]
    public void NewVersionOrChangedContent_ImportsAgain()
    {
        using var directory = new TestDirectory();
        WriteProfile(directory);
        using var db = directory.CreateContext();
        BundledLibraryImport.Run(db, directory.File("profile"), "2.0.0-beta.6", new RecordingServiceLog());
        WriteProfile(directory, "# Review v2");

        var report = BundledLibraryImport.Run(db, directory.File("profile"), "2.0.0-beta.6", new RecordingServiceLog());

        Assert.NotNull(report);
        Assert.Equal("# Review v2", db.Skills.Single().Content);
    }

    [Fact]
    public void ImportThrows_IsLoggedAndReturnsNull()
    {
        using var directory = new TestDirectory();
        Directory.CreateDirectory(directory.File("profile"));
        File.WriteAllText(directory.File("profile/configure.json"), "{ not json");
        using var db = directory.CreateContext();
        var log = new RecordingServiceLog();

        var report = BundledLibraryImport.Run(db, directory.File("profile"), "2.0.0-beta.6", log);

        Assert.Null(report);
        Assert.Contains(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error && e.Category == "Library");
    }

    [Fact]
    public void NoProfileFolder_DoesNothing()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        Assert.Null(BundledLibraryImport.Run(db, directory.File("missing"), "2.0.0-beta.6", new RecordingServiceLog()));
        Assert.Null(db.SchemaInfo.SingleOrDefault()?.LibraryMarker);
    }
}
