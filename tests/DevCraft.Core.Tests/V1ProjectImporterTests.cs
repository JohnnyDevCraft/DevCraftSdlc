using DevCraft.Core.Domain;
using DevCraft.Core.Migration;

namespace DevCraft.Core.Tests;

public class V1ProjectImporterTests
{
    private const string F1 = "11111111-1111-1111-1111-111111111111";
    private const string F2 = "22222222-2222-2222-2222-222222222222";
    private const string F3 = "33333333-3333-3333-3333-333333333333";

    private const string Spec1 = """
        # Feature: Pricing cleanup

        ## Feature Reference

        - Feature Name: Pricing cleanup

        ## Work Item

        - Work Item Source: Trello
        - Work Item ID: 27
        - Work Item Title: Feature: XMPS pricing cleanup
        - Work Item URL: https://trello.com/c/buSxS23t
        - Work Item Summary: Make editions easier to browse.

        ## Overview

        Editions get a pricing flag and a one-column list.

        ## Reproduction Steps

        1. Open Pricing.
        2. See every edition.

        ## Acceptance Criteria

        - Only flagged editions show.

        ## Notes

        None.
        """;

    private sealed class Profile : IDisposable
    {
        public Profile()
        {
            Home = Directory.Path;
            Root = System.IO.Path.Combine(Directory.Path, "profile", ".DevCraft");
            GroupA = System.IO.Path.Combine(Directory.Path, "Source", "groupA");
            GroupB = System.IO.Path.Combine(Directory.Path, "Source", "groupB");
            P1 = System.IO.Path.Combine(GroupA, "p1");
            P1Clone = System.IO.Path.Combine(GroupB, "p1");
            P2 = System.IO.Path.Combine(GroupA, "p2");
            foreach (var folder in new[] { P1, P1Clone, P2 })
            {
                System.IO.Directory.CreateDirectory(folder);
            }

            Write(System.IO.Path.Combine(Root, "features", "projects.json"), $$"""
                {
                  "Projects": [
                    {
                      "id": "9dd05571-0e1b-472f-bfbe-5949f991b923",
                      "name": "Pricing Site",
                      "slug": "pricing-site",
                      "repo-name": "pricing",
                      "repo-remote": "github.com/acme/pricing",
                      "working-copies": [ { "path": "{{Json(P1)}}" }, { "path": "{{Json(P1Clone)}}" } ],
                      "features": [
                        { "id": "{{F1}}", "feature-name": "Pricing cleanup", "slug": "pricing", "description": "Index description.",
                          "folder-name": "{{F1}}", "storage-type": "system-central", "work-item-id": null, "work-item-title": null,
                          "external-reference": null, "branch": "feature/pricing", "status": "Complete" }
                      ]
                    },
                    {
                      "id": "project-two",
                      "name": "Watcher",
                      "slug": "watcher",
                      "repo-name": "watcher",
                      "repo-remote": null,
                      "working-copies": [ { "path": "{{Json(P2)}}" } ],
                      "features": [
                        { "id": "{{F2}}", "feature-name": "Old name", "slug": "foundation", "description": "Old.",
                          "folder-name": "{{F2}}", "storage-type": "repo-central", "status": "Implementation" }
                      ]
                    }
                  ]
                }
                """);

            var central = System.IO.Path.Combine(Root, "features", F1);
            Write(System.IO.Path.Combine(central, "spec.md"), Spec1);
            Write(System.IO.Path.Combine(central, "tasks.md"), "# Tasks");
            Write(System.IO.Path.Combine(central, "dossier.md"), "# Dossier from Trello");
            Write(System.IO.Path.Combine(central, "notes", "device-checklist.md"), "# Checklist");
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(central, "screenshots"));
            File.WriteAllBytes(System.IO.Path.Combine(central, "screenshots", "a.png"), [0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 0]);

            // The same feature also has a repo copy: system storage wins for spec.md; the repo-only file is added.
            var repoCopy = System.IO.Path.Combine(P1, ".devcraft", "features", F1);
            Write(System.IO.Path.Combine(repoCopy, "spec.md"), "# Stale repo spec");
            Write(System.IO.Path.Combine(repoCopy, "contract.md"), "# Contract");
            Write(System.IO.Path.Combine(P1, ".devcraft", "ARCH.md"), "# Pricing architecture");

            Write(System.IO.Path.Combine(P2, ".devcraft", "configure.json"), $$"""
                {
                  "ProjectKey": "project-two",
                  "SelectedFeatureStorage": "repo-central",
                  "Features": [
                    { "Name": "Solution Foundation", "Slug": "foundation", "ShortDescription": "Scaffold it.", "FolderName": "{{F2}}",
                      "StorageType": "repo-central", "ExternalReference": "https://dev.azure.com/acme/web/_workitems/edit/42",
                      "Status": "Discovery", "WorkItemId": "42", "Branch": "feature/42", "WorkItemTitle": null },
                    { "Name": "Repo only", "Slug": "repo-only", "ShortDescription": "Only in the repo.", "FolderName": "{{F3}}",
                      "StorageType": "repo-central", "ExternalReference": null, "Status": "Research" }
                  ]
                }
                """);
            Write(System.IO.Path.Combine(P2, ".devcraft", "features", F2, "spec.md"), "# Foundation\n\n## Overview\n\nScaffold the solution.\n");
            Write(System.IO.Path.Combine(P2, ".devcraft", "features", F2, "results.md"), "# Results");
            Write(System.IO.Path.Combine(P2, ".devcraft", "features", F3, "spec.md"), "# Repo only\n");
        }

        public TestDirectory Directory { get; } = new();
        public string Home { get; }
        public string Root { get; }
        public string GroupA { get; }
        public string GroupB { get; }
        public string P1 { get; }
        public string P1Clone { get; }
        public string P2 { get; }

        private static string Json(string path) => path.Replace("\\", "\\\\");

        private static void Write(string path, string text)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        public void Dispose() => Directory.Dispose();
    }

    [Fact]
    public void Import_CreatesProjectsReposAndGroupsByContainingFolder()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();

        var report = new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        Assert.Empty(report.Errors);
        Assert.Equal(2, report.ProjectsAdded);
        Assert.Equal(3, report.ReposAdded);
        Assert.Equal(2, report.GroupsAdded);
        var groups = db.RepoGroups.OrderBy(g => g.Name).ToList();
        Assert.Equal(["groupA", "groupB"], groups.Select(g => g.Name));
        Assert.Equal(profile.GroupA, groups[0].Path);
        var pricing = db.Projects.Single(p => p.Name == "Pricing Site");
        Assert.Equal("https://github.com/acme/pricing", pricing.RemoteRepoUrl);
        Assert.Equal("# Pricing architecture", pricing.Architecture);
        Assert.Equal(2, db.Repos.Count(r => r.ProjectId == pricing.Id));
    }

    [Fact]
    public void Import_ExistingGroupWrittenWithTilde_IsReused()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();
        db.RepoGroups.Add(new RepoGroup { Name = "mine", Path = "~/Source/groupA", SortOrder = 1 });
        db.SaveChanges();

        var report = new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        Assert.Equal(1, report.GroupsAdded);
        Assert.Equal(2, db.Repos.Count(r => r.RepoGroup!.Name == "mine"));
    }

    [Fact]
    public void Import_ExistingProjectByName_IsReused()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();
        db.Projects.Add(new Project { Name = "watcher", RemoteRepoUrl = "https://example.test/w" });
        db.SaveChanges();

        var report = new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        Assert.Equal(1, report.ProjectsAdded);
        Assert.Equal(2, db.Projects.Count());
        Assert.Equal(2, db.Features.Count(f => f.Project.Name == "watcher"));
    }

    /// <summary>WI-151 R6, TEST-026: a blank remote is filled from the V1 index; a stored one is never overwritten.</summary>
    [Fact]
    public void V1ImportFillsBlankNeverOverwrites()
    {
        using var profile = new Profile();
        using (var db = profile.Directory.CreateContext())
        {
            db.Projects.Add(new Project { Name = "Pricing Site", RemoteRepoUrl = "" });
            db.Projects.Add(new Project { Name = "Watcher", RemoteRepoUrl = "https://example.test/kept" });
            db.SaveChanges();

            new V1ProjectImporter(db, profile.Home).Import(profile.Root);
        }

        using var reread = profile.Directory.CreateContext();
        Assert.Equal("https://github.com/acme/pricing", reread.Projects.Single(p => p.Name == "Pricing Site").RemoteRepoUrl);
        Assert.Equal("https://example.test/kept", reread.Projects.Single(p => p.Name == "Watcher").RemoteRepoUrl);
    }

    /// <summary>
    /// WI-151 review iteration 3, S1 (security L1): a new Project never stores a V1 index remote that is not a repository
    /// address; it is created blank (local-only) instead.
    /// </summary>
    [Fact]
    public void V1ImportNeverStoresAnOptionLikeRemoteOnANewProject()
    {
        using var profile = new Profile();
        var index = System.IO.Path.Combine(profile.Root, "features", "projects.json");
        File.WriteAllText(index, File.ReadAllText(index).Replace("github.com/acme/pricing", "--upload-pack=touch /tmp/x"));
        using (var db = profile.Directory.CreateContext())
        {
            var report = new V1ProjectImporter(db, profile.Home).Import(profile.Root);
            Assert.Empty(report.Errors);
        }

        using var reread = profile.Directory.CreateContext();
        Assert.Equal("", reread.Projects.Single(p => p.Name == "Pricing Site").RemoteRepoUrl);
    }

    [Fact]
    public void Import_FeatureFromSystemStorage_WorkItemFieldsComeFromTheFolder()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();

        new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        var feature = db.Features.Single(f => f.Id == Guid.Parse(F1));
        var item = db.WorkItems.Single(w => w.Id == feature.WorkItemId);
        Assert.Equal("Feature: XMPS pricing cleanup", item.Name);
        Assert.Equal(WorkItemSystem.Trello, item.System);
        Assert.Equal("27", item.ExternalId);
        Assert.Equal("https://trello.com/c/buSxS23t", item.ExternalUrl);
        Assert.Equal("Editions get a pricing flag and a one-column list.", item.Description);
        Assert.Equal("1. Open Pricing.\n2. See every edition.", item.RepoSteps);
        Assert.Equal("- Only flagged editions show.", item.AcceptanceCriteria);
        Assert.Equal("# Dossier from Trello", item.Dossier);
        Assert.Equal(AutomationLevel.None, item.AutomationLevel);
        Assert.Equal(WorkItemStatus.Complete, item.Status);
        Assert.Equal(FeatureStatus.Complete, feature.Status);
        Assert.Equal("feature/pricing", feature.Branch);
        Assert.True(db.WorkItemProjects.Any(p => p.WorkItemId == item.Id && p.ProjectId == feature.ProjectId && p.Writes));
    }

    [Fact]
    public void Import_FeatureDocuments_AreAttachedWithTheirContents()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();

        var report = new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        var docs = db.FeatureDocs.Where(d => d.FeatureId == Guid.Parse(F1)).ToList();
        Assert.Equal(Spec1, docs.Single(d => d.Type == FileType.Spec).Contents);
        Assert.Equal("# Tasks", docs.Single(d => d.Type == FileType.Tasks).Contents);
        Assert.Equal("# Dossier from Trello", docs.Single(d => d.Type == FileType.WorkItemDossier).Contents);
        var attachments = docs.Where(d => d.Type == FileType.Attachment).OrderBy(d => d.FileName).ToList();
        Assert.Equal(["contract.md", "notes/device-checklist.md"], attachments.Select(d => d.FileName));
        Assert.Equal("# Checklist", attachments[1].Contents);
        Assert.Equal(1, report.BinaryFilesSkipped);
    }

    [Fact]
    public void Import_RepoStorageFeature_RepoOwnsNameAndWorkItemIndexOwnsStatus()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();

        new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        var feature = db.Features.Single(f => f.Id == Guid.Parse(F2));
        var item = db.WorkItems.Single(w => w.Id == feature.WorkItemId);
        Assert.Equal("Solution Foundation", feature.Name);
        Assert.Equal(FeatureStatus.Implementation, feature.Status);
        Assert.Equal("feature/42", feature.Branch);
        Assert.Equal(WorkItemSystem.ADO, item.System);
        Assert.Equal("42", item.ExternalId);
        Assert.Equal("Scaffold the solution.", item.Description);
        Assert.Equal(WorkItemStatus.InProgress, item.Status);
        Assert.Contains(db.FeatureDocs.Where(d => d.FeatureId == feature.Id), d => d.Type == FileType.Results);
    }

    [Fact]
    public void Import_FeatureOnlyInRepoConfiguration_IsImported()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();

        new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        var feature = db.Features.Single(f => f.Id == Guid.Parse(F3));
        Assert.Equal("Repo only", feature.Name);
        Assert.Equal(FeatureStatus.Research, feature.Status);
        Assert.Equal("Only in the repo.", db.WorkItems.Single(w => w.Id == feature.WorkItemId).Description);
    }

    [Fact]
    public void Import_OneWorkItemPerFeatureWithNewNumbers()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();
        db.WorkItems.Add(new WorkItem { Name = "Existing", Number = 7 });
        db.SaveChanges();

        var report = new V1ProjectImporter(db, profile.Home).Import(profile.Root);

        Assert.Equal(3, report.FeaturesAdded);
        Assert.Equal(3, report.WorkItemsAdded);
        Assert.Equal([7, 8, 9, 10], db.WorkItems.OrderBy(w => w.Number).Select(w => w.Number));
    }

    [Fact]
    public void Import_SecondRun_AddsNothing()
    {
        using var profile = new Profile();
        using var db = profile.Directory.CreateContext();
        var importer = new V1ProjectImporter(db, profile.Home);
        importer.Import(profile.Root);

        var second = importer.Import(profile.Root);

        Assert.Equal(0, second.ProjectsAdded + second.ReposAdded + second.GroupsAdded + second.FeaturesAdded + second.DocumentsAdded);
        Assert.Equal(3, second.FeaturesSkipped);
        Assert.Equal(3, db.Features.Count());
        Assert.Equal(3, db.WorkItems.Count());
    }

    [Fact]
    public void Import_FeatureWithoutDescriptionOrFolder_StillImports()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var root = Path.Combine(directory.Path, ".DevCraft");
        Directory.CreateDirectory(Path.Combine(root, "features"));
        File.WriteAllText(Path.Combine(root, "features", "projects.json"),
            """{ "Projects": [ { "id": "p", "name": "Bare", "working-copies": [], "features": [ { "feature-name": "NPC Tracker", "folder-name": "missing", "status": "Discovery" } ] } ] }""");

        var report = new V1ProjectImporter(db, directory.Path).Import(root);

        Assert.Equal(1, report.FeaturesAdded);
        Assert.Equal("", db.Features.Single().Description);
        Assert.Contains(report.Notes, n => n.Contains("NPC Tracker"));
    }

    [Fact]
    public void Import_NoProjectsIndex_ReportsError()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        var report = new V1ProjectImporter(db, directory.Path).Import(directory.Path);

        Assert.Contains("projects.json", Assert.Single(report.Errors));
    }
}

public class SpecFieldsTests
{
    [Fact]
    public void Read_MissingSections_AreNull()
    {
        var fields = SpecFields.Read("# Title\n\nJust text.\n");

        Assert.Null(fields.Title);
        Assert.Null(fields.Overview);
        Assert.Null(fields.AcceptanceCriteria);
        Assert.Null(fields.ReproSteps);
    }

    [Theory]
    [InlineData("## Steps to Reproduce")]
    [InlineData("## Repro Steps")]
    [InlineData("### Reproduction")]
    public void Read_ReproductionHeadings(string heading)
    {
        var fields = SpecFields.Read($"# T\n\n{heading}\n\nDo this.\n\n## Next\n\nOther.\n");

        Assert.Equal("Do this.", fields.ReproSteps);
    }

    [Fact]
    public void Read_SubsectionsStayInsideTheirSection()
    {
        var fields = SpecFields.Read("## Acceptance Criteria\n\n### AC-1\n\n- One\n\n## Notes\n\nx\n");

        Assert.Equal("### AC-1\n\n- One", fields.AcceptanceCriteria);
    }

    [Fact]
    public void Read_WorkItemSectionPlaceholders_AreIgnored()
    {
        var fields = SpecFields.Read("## Work Item\n\n- Work Item Source: None\n- Work Item ID: N/A\n- Work Item Title:\n");

        Assert.Null(fields.Source);
        Assert.Null(fields.Id);
        Assert.Null(fields.Title);
    }
}

public class V1SituationImporterTests
{
    private static string Profile(TestDirectory directory)
    {
        var root = Path.Combine(directory.Path, ".DevCraft");
        var situation = Path.Combine(root, "situation");
        Directory.CreateDirectory(situation);
        File.WriteAllText(Path.Combine(situation, "people.json"), """
            [ { "RowId": "759912e5d20b426c82a1f45fe6c494d4", "FirstName": "Ada", "LastName": "Lovelace", "Email": "ada@example.test",
                "Phone": "555", "Relation": "Mentor", "Status": "INACTIVE", "JobTitle": "Engineer", "AssignedTeam": "R&D",
                "Organization": "Analytical", "InactiveDate": "2026-10-01T00:00:00Z" } ]
            """);
        File.WriteAllText(Path.Combine(situation, "log-entries.json"), """
            [ { "RowId": "ea0213e26cdf4e1899971d83bef9f647", "DateTime": "2026-10-11T17:47:34.521831-04:00", "LogData": "Dinner.", "IsCompressed": true },
              { "RowId": "ea0213e26cdf4e1899971d83bef9f648", "DateTime": "2026-10-12T09:00:00-04:00", "LogData": "Work.", "IsCompressed": false } ]
            """);
        File.WriteAllText(Path.Combine(situation, "summaries.json"), """
            [ { "RowId": "4e1a730699824ecfb9ff0863740aa5c7", "DateTime": "2026-10-11T17:45:53-04:00", "SummaryData": "Week.", "Type": "week", "IsCompressed": false },
              { "RowId": "4e1a730699824ecfb9ff0863740aa5c8", "DateTime": "2026-10-11T17:45:53-04:00", "SummaryData": "?", "Type": "fortnight", "IsCompressed": false } ]
            """);
        File.WriteAllText(Path.Combine(root, "configure.json"), """{ "SituationStorage": "file" }""");
        return root;
    }

    [Fact]
    public void Import_CopiesPeopleEntriesAndSummaries()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        var report = new V1SituationImporter(db).Import(Profile(directory));

        Assert.Equal(1, report.PeopleAdded);
        Assert.Equal(2, report.LogEntriesAdded);
        Assert.Equal(1, report.SummariesAdded);
        Assert.Contains(report.Errors, e => e.Contains("fortnight"));
        var person = db.People.Single();
        Assert.Equal("ada@example.test", person.EmailAddress);
        Assert.Equal("Analytical", person.Company);
        Assert.Equal("R&D", person.Division);
        Assert.Equal("Engineer", person.Role);
        Assert.False(person.Active);
        var first = db.SALogEntries.OrderBy(e => e.LogDate).First();
        Assert.True(Math.Abs((first.LogDate - new DateTime(2026, 10, 11, 21, 47, 34, DateTimeKind.Utc)).TotalSeconds) < 1);
        Assert.Equal("Dinner.", first.Contents);
        Assert.True(first.LegacySummarized); // the fixture's "IsCompressed": true entry (R7.11)
        Assert.False(db.SALogEntries.Single(e => e.Contents == "Work.").LegacySummarized);
        Assert.Equal(SummaryType.Weekly, db.LogSummaries.Single().SummaryType);
    }

    [Fact]
    public void Import_SecondRun_AddsNothing()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var root = Profile(directory);
        new V1SituationImporter(db).Import(root);

        var second = new V1SituationImporter(db).Import(root);

        Assert.Equal(0, second.PeopleAdded + second.LogEntriesAdded + second.SummariesAdded);
        Assert.Equal(4, second.Skipped);
    }

    [Fact]
    public void Import_DatabaseStorage_ExplainsToUseTheCli()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var root = Profile(directory);
        File.WriteAllText(Path.Combine(root, "configure.json"), """{ "SituationStorage": "database", "SituationConnection": "mongodb://x" }""");

        var report = new V1SituationImporter(db).Import(root);

        Assert.Contains("devcraft migrate", Assert.Single(report.Errors));
        Assert.Empty(db.People);
    }

    [Fact]
    public void Import_NoSituationFolder_ReportsError()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        var report = new V1SituationImporter(db).Import(directory.Path);

        Assert.Single(report.Errors);
    }
}
