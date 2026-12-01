using DevCraft.Cli;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Cli.Tests;

public class V1MigratorTests
{
    private const string ProjectKey = "11111111-2222-3333-4444-555555555555";
    private const string OpenFeature = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string DoneFeature = "aaaaaaaa-0000-0000-0000-000000000002";

    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            Profile = Path.Combine(Root.Path, "profile");
            Install = Path.Combine(Root.Path, "install");
            WorkingCopy = Path.Combine(Root.Path, "repos", "main", "DevCraftSdlc");
            Directory.CreateDirectory(Path.Combine(Profile, "skills"));
            Directory.CreateDirectory(Path.Combine(Profile, "features", OpenFeature));
            Directory.CreateDirectory(Path.Combine(Profile, "features", DoneFeature));
            Directory.CreateDirectory(Path.Combine(Profile, "situation"));
            Directory.CreateDirectory(Path.Combine(WorkingCopy, ".devcraft"));
            Directory.CreateDirectory(Install);
            File.WriteAllText(Path.Combine(Profile, "skills", "Review.md"), "# Review skill");
            File.WriteAllText(Path.Combine(Profile, "configure.json"), """
                {
                  "Skills": [ { "Slug": "review", "Name": "Review", "Description": "d", "Path": "skills/Review.md" } ],
                  "Standards": [], "Architectures": [], "Templates": [], "ProjectTypes": [], "FeatureStorageTypes": [],
                  "SupportedClients": [], "SituationEnabled": true, "SituationScale": "weeks", "SituationStorage": "file",
                  "SchemaVersion": 1,
                  "GitTooling": { "BranchTemplate": "{user}/{type}/{ticket}-{description}", "BranchVariables": { "user": "john" } }
                }
                """);
            File.WriteAllText(Path.Combine(Profile, "features", "projects.json"), $$"""
                {
                  "Projects": [
                    {
                      "id": "{{ProjectKey}}", "name": "DevCraft", "slug": "devcraft", "repo-name": "DevCraftSdlc",
                      "repo-remote": "github.com/example/DevCraftSdlc",
                      "working-copies": [ { "path": "{{WorkingCopy.Replace("\\", "\\\\")}}", "branch": "master" } ],
                      "features": [
                        { "id": "{{OpenFeature}}", "feature-name": "Board", "slug": "board", "description": "Kanban",
                          "folder-name": "{{OpenFeature}}", "storage-type": "system-central", "work-item-id": "PROJ-7",
                          "work-item-title": "Build the board", "external-reference": "https://example.atlassian.net/browse/PROJ-7",
                          "branch": "john/feature/proj-7", "status": "Review" },
                        { "id": "{{DoneFeature}}", "feature-name": "Logo", "slug": "logo", "description": "Logo",
                          "folder-name": "{{DoneFeature}}", "storage-type": "system-central", "status": "Complete" }
                      ]
                    }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(Profile, "features", OpenFeature, "spec.md"), "# Spec");
            File.WriteAllText(Path.Combine(Profile, "features", OpenFeature, "analysis.md"), "# Analysis");
            File.WriteAllText(Path.Combine(Profile, "features", OpenFeature, "dossier.md"), "# Dossier");
            File.WriteAllText(Path.Combine(Profile, "features", OpenFeature, "notes.txt"), "stray");
            File.WriteAllText(Path.Combine(WorkingCopy, ".devcraft", "ARCH.md"), "# Architecture");
            File.WriteAllText(Path.Combine(WorkingCopy, ".devcraft", "GOV.md"), "# Governance");
            File.WriteAllText(Path.Combine(Profile, "situation", "people.json"), """
                [ { "RowId": "p1", "FirstName": "Ada", "LastName": "Lovelace", "Email": "ada@example.test", "Phone": "1",
                    "Relation": "Peer", "Status": "INACTIVE", "JobTitle": "Engineer", "AssignedTeam": "Core",
                    "Organization": "Example", "InactiveDate": "2026-01-01T00:00:00+00:00" } ]
                """);
            File.WriteAllText(Path.Combine(Profile, "situation", "log-entries.json"), """
                [ { "RowId": "l1", "DateTime": "2026-11-01T10:00:00+00:00", "LogData": "Met the team", "IsCompressed": false } ]
                """);
            File.WriteAllText(Path.Combine(Profile, "situation", "summaries.json"), """
                [ { "RowId": "s1", "DateTime": "2026-11-07T10:00:00+00:00", "SummaryData": "Week", "Type": "week", "IsCompressed": false },
                  { "RowId": "s2", "DateTime": "2026-11-08T10:00:00+00:00", "SummaryData": "Odd", "Type": "fortnight", "IsCompressed": false } ]
                """);
            File.WriteAllText(Path.Combine(Profile, "soul.md"), "- Name: Operator");
        }

        public TestDirectory Root { get; } = new();
        public string Profile { get; }
        public string Install { get; }
        public string WorkingCopy { get; }
        public string AppConfigPath => Path.Combine(Install, "AppConfig.json");

        public DevCraftDbContext Db()
        {
            var options = new DbContextOptionsBuilder<DevCraftDbContext>()
                .UseSqlite($"Data Source={Path.Combine(Root.Path, "v2.db")};Pooling=False")
                .Options;
            var db = new DevCraftDbContext(options);
            DatabaseInitializer.Initialize(db);
            return db;
        }

        public V1MigrationReport Migrate()
        {
            using var db = Db();
            return new V1Migrator(Profile, AppConfigPath, db).Migrate();
        }

        public void Dispose() => Root.Dispose();
    }

    [Fact]
    public void Migrate_FeatureBecomesWorkItemWithNoneAutomation()
    {
        using var fixture = new Fixture();

        fixture.Migrate();

        using var db = fixture.Db();
        var feature = db.Features.Include(f => f.WorkItem).Single(f => f.Id == Guid.Parse(OpenFeature));
        Assert.Equal(FeatureStatus.Approval, feature.Status);
        Assert.Equal("john/feature/proj-7", feature.Branch);
        Assert.Equal(AutomationLevel.None, feature.WorkItem.AutomationLevel);
        Assert.Equal(WorkItemSystem.Jira, feature.WorkItem.System);
        Assert.Equal("PROJ-7", feature.WorkItem.ExternalId);
        Assert.Equal("Build the board", feature.WorkItem.Name);
        Assert.Equal(WorkItemStatus.InProgress, feature.WorkItem.Status);
        Assert.Equal("# Dossier", feature.WorkItem.Dossier);
        var done = db.Features.Include(f => f.WorkItem).Single(f => f.Id == Guid.Parse(DoneFeature));
        Assert.Equal(WorkItemSystem.AdHoc, done.WorkItem.System);
        Assert.Equal(WorkItemStatus.Complete, done.WorkItem.Status);
        Assert.Equal(2, db.WorkItems.Select(w => w.Number).Distinct().Count());
    }

    [Fact]
    public void Migrate_ArtifactsBecomeFeatureDocs_AndOtherFilesAreAttached()
    {
        using var fixture = new Fixture();

        var report = fixture.Migrate();

        using var db = fixture.Db();
        var docs = db.FeatureDocs.Where(d => d.FeatureId == Guid.Parse(OpenFeature)).ToList();
        Assert.Contains(docs, d => d.Type == FileType.Spec && d.Contents == "# Spec");
        Assert.Contains(docs, d => d.Type == FileType.Analysis && d.Contents == "# Analysis");
        Assert.Contains(docs, d => d.Type == FileType.Attachment && d.FileName == "notes.txt");
        Assert.DoesNotContain(report.Unmapped, line => line.Contains("notes.txt"));
    }

    [Fact]
    public void Migrate_ProjectsReposCatalogAndSituation()
    {
        using var fixture = new Fixture();

        var report = fixture.Migrate();

        using var db = fixture.Db();
        var project = db.Projects.Single();
        Assert.Equal(Guid.Parse(ProjectKey), project.Id);
        Assert.Equal("https://github.com/example/DevCraftSdlc", project.RemoteRepoUrl);
        Assert.Equal("# Architecture", project.Architecture);
        Assert.Equal("# Governance", project.Governance);
        var repo = db.Repos.Include(r => r.RepoGroup).Single();
        Assert.Equal("DevCraftSdlc", repo.FolderName);
        Assert.Equal(Path.GetDirectoryName(fixture.WorkingCopy), repo.RepoGroup!.Path);
        Assert.Equal("# Review skill", db.Skills.Single(s => s.Name == "Review").Content);
        var person = db.People.Single();
        Assert.Equal("ada@example.test", person.EmailAddress);
        Assert.Equal("Engineer", person.Role);
        Assert.False(person.Active);
        Assert.Equal(LogContext.General, db.SALogEntries.Single().ContextType);
        Assert.Equal(SummaryType.Weekly, db.LogSummaries.Single().SummaryType);
        Assert.Contains(report.Unmapped, line => line.Contains("fortnight"));
    }

    [Fact]
    public void Migrate_CarriesSettingsAndSoulBesideAppConfig()
    {
        using var fixture = new Fixture();

        fixture.Migrate();

        var config = AppConfigStore.Load(fixture.AppConfigPath);
        Assert.Equal("{user}/{type}/{ticket}-{description}", config.Git.BranchTemplate);
        Assert.Equal("john", config.Git.BranchVariables["user"]);
        Assert.Equal("- Name: Operator", File.ReadAllText(Path.Combine(fixture.Install, "soul.md")));
    }

    [Fact]
    public void Migrate_SecondRun_SkipsExisting()
    {
        using var fixture = new Fixture();
        fixture.Migrate();

        var second = fixture.Migrate();

        using var db = fixture.Db();
        Assert.Equal(2, db.Features.Count());
        Assert.Equal(2, db.WorkItems.Count());
        Assert.Single(db.Projects);
        Assert.Single(db.People);
        Assert.Equal(0, second.FeaturesMigrated);
    }

    [Fact]
    public void Migrate_BacksUpAndLeavesV1Untouched()
    {
        using var fixture = new Fixture();
        var before = File.ReadAllText(Path.Combine(fixture.Profile, "features", "projects.json"));

        var report = fixture.Migrate();

        Assert.Equal(before, File.ReadAllText(Path.Combine(fixture.Profile, "features", "projects.json")));
        Assert.True(File.Exists(Path.Combine(report.BackupFolder, "features", "projects.json")));
        Assert.True(File.Exists(Path.Combine(report.BackupFolder, "features", OpenFeature, "spec.md")));
    }
}
