using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

public class SchemaUpgraderTests
{
    [Fact]
    public void Initialize_Version1Database_AddsInitPlanAndRecordsVersion2()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE \"WorkItems\" DROP COLUMN \"InitPlan\"");
            context.Database.ExecuteSqlRaw("DROP TABLE \"TrelloWatchers\"");
            DropVersion3Columns(context);
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 1 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            context.WorkItems.Add(new WorkItem { Name = "Planned", Number = 1, InitPlan = "{}" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal("{}", context.WorkItems.Single().InitPlan);
        }
    }

    [Fact]
    public void Initialize_NewDatabase_StartsAtCurrentVersion()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();

        DatabaseInitializer.Initialize(context);

        Assert.Equal(11, DatabaseInitializer.CurrentSchemaVersion);
        Assert.Equal(11, context.SchemaInfo.Single().Version);
    }

    [Fact]
    public void Initialize_Version2DatabaseThatAlreadyHasTheTable_StillUpgrades()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 2 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
        }
    }

    [Fact]
    public void Initialize_Version2Database_AddsTrelloWatchersTable()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("DROP TABLE \"TrelloWatchers\"");
            DropVersion3Columns(context);
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 2 });
            context.WorkItems.Add(new WorkItem { Name = "Kept", Number = 1 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            context.AgentSystems.Add(new AgentSystem { Name = "Claude Code", Executable = "claude", InteractiveArguments = "--dangerously-skip-permissions" });
            context.TrelloWatchers.Add(new TrelloWatcher { BoardId = "B1", BoardName = "Board", IntakeListId = "L1", IntakeListName = "In", ImportedListId = "L2", ImportedListName = "Done" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal("In", context.TrelloWatchers.Single().IntakeListName);
            Assert.Equal("Kept", context.WorkItems.Single().Name);
            Assert.Equal("--dangerously-skip-permissions", context.AgentSystems.Single().InteractiveArguments);
        }
    }

    [Fact]
    public void Initialize_Version3Database_AddsFeatureDocFileName()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE \"FeatureDocs\" DROP COLUMN \"FileName\"");
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 3 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            var (_, _, feature) = Seed.Feature(context, FeatureStatus.Discovery, AutomationLevel.None);
            context.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Attachment, FileName = "notes/a.md", Contents = "# A" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal("notes/a.md", context.FeatureDocs.Single().FileName);
        }
    }

    private static void DropVersion3Columns(DevCraftDbContext context)
    {
        context.Database.ExecuteSqlRaw("ALTER TABLE \"FeatureDocs\" DROP COLUMN \"FileName\"");
        context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentSystems\" DROP COLUMN \"InteractiveArguments\"");
        context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentRuns\" DROP COLUMN \"Interactive\"");
    }

    [Fact]
    public void FileType_IncludesWorkItemDossier()
    {
        Assert.True(Enum.IsDefined(FileType.WorkItemDossier));
    }

    private static Guid SeedHeldCopy(DevCraftDbContext context, AutomationLevel automation, string? branch = null, bool withRun = false)
    {
        var group = new RepoGroup { Name = "repos", Path = "/repos" };
        var (project, _, feature) = Seed.Feature(context, FeatureStatus.Implementation, automation);
        var repo = new Repo { Project = project, RepoGroup = group, FolderName = "p" };
        context.Repos.Add(repo);
        feature.Repo = repo;
        feature.Branch = branch;
        if (withRun)
        {
            context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = feature.Id, EndedAt = DateTime.UtcNow });
        }

        context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 4 });
        context.SaveChanges();
        return feature.Id;
    }

    [Fact]
    public void UpgradeFrom4_ReleasesCopyFromIdleFeature()
    {
        using var directory = new TestDirectory();
        Guid id;
        using (var context = directory.CreateContext())
        {
            id = SeedHeldCopy(context, AutomationLevel.None);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Null(context.Features.Single(f => f.Id == id).RepoId);
        }
    }

    [Theory]
    [InlineData(AutomationLevel.None, "feature/x", false)]
    [InlineData(AutomationLevel.None, null, true)]
    [InlineData(AutomationLevel.Full, null, false)]
    public void UpgradeFrom4_KeepsCopyOnFeatureWithBranchRunOrAutomation(AutomationLevel automation, string? branch, bool withRun)
    {
        using var directory = new TestDirectory();
        Guid id;
        using (var context = directory.CreateContext())
        {
            id = SeedHeldCopy(context, automation, branch, withRun);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.NotNull(context.Features.Single(f => f.Id == id).RepoId);
        }
    }

    [Fact]
    public void UpgradeFrom4_AddsAddedByAndChangedByAgent()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE \"WorkItemProjects\" DROP COLUMN \"AddedBy\"");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"WorkItemProjects\" DROP COLUMN \"ChangedByAgent\"");
            context.Database.ExecuteSqlRaw("DROP TABLE \"TrelloCardFailures\"");
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 4 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            Seed.Feature(context);
            context.TrelloCardFailures.Add(new TrelloCardFailure { WatcherId = Guid.NewGuid(), CardId = "c1", Reason = "No label" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var link = context.WorkItemProjects.Single();
            Assert.Equal(ProjectLinkSource.Operator, link.AddedBy);
            Assert.False(link.ChangedByAgent);
            Assert.Equal("c1", context.TrelloCardFailures.Single().CardId);
        }
    }

    [Fact]
    public void UpgradeFrom4_MovesPlanProjectsIntoWorkItemProjects()
    {
        using var directory = new TestDirectory();
        Guid itemId, api, web;
        using (var context = directory.CreateContext())
        {
            var apiProject = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
            var webProject = new Project { Name = "Web", RemoteRepoUrl = "https://example.test/web" };
            context.Projects.AddRange(apiProject, webProject);
            context.SaveChanges();
            (api, web) = (apiProject.Id, webProject.Id);
            var item = new WorkItem { Name = "Waiting", Number = 1, Status = WorkItemStatus.Ready };
            item.Projects.Add(new WorkItemProject { ProjectId = web, Writes = false });
            item.InitPlan = "{\"projects\":[{\"projectId\":\"" + api + "\",\"writes\":true},{\"projectId\":\"" + web + "\",\"writes\":false}],"
                            + "\"features\":[{\"projectId\":\"" + api + "\",\"name\":\"Login API\",\"description\":null,\"spec\":null}]}";
            context.WorkItems.Add(item);
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 4 });
            context.SaveChanges();
            itemId = item.Id;
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            var links = context.WorkItemProjects.Where(p => p.WorkItemId == itemId).ToList();
            Assert.Equal(2, links.Count);
            var apiLink = links.Single(l => l.ProjectId == api);
            Assert.True(apiLink.Writes);
            Assert.Equal(ProjectLinkSource.Agent, apiLink.AddedBy);
            Assert.Equal(ProjectLinkSource.Operator, links.Single(l => l.ProjectId == web).AddedBy);
            var plan = context.WorkItems.Single(w => w.Id == itemId).InitPlan!;
            Assert.DoesNotContain("\"projects\"", plan);
            Assert.Contains("Login API", plan);
        }
    }

    [Fact]
    public void UpgradeFrom5_AddsBeta6Columns_AndKeepsRows()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            foreach (var table in new[] { "Skills", "Standards", "Architectures", "Governance", "ProjectTemplates" })
            {
                context.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" DROP COLUMN \"Slug\"");
                context.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" DROP COLUMN \"Source\"");
                context.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" DROP COLUMN \"ImportedHash\"");
            }

            context.Database.ExecuteSqlRaw("ALTER TABLE \"LogSummaries\" DROP COLUMN \"CoveredFrom\"");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"LogSummaries\" DROP COLUMN \"CoveredTo\"");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"Repos\" DROP COLUMN \"Missing\"");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"SchemaInfo\" DROP COLUMN \"LibraryMarker\"");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentSystems\" DROP COLUMN \"ResolvedPath\"");
            context.Database.ExecuteSqlRaw("INSERT INTO \"Skills\" (\"Id\", \"Name\", \"Content\") VALUES ('11111111-1111-1111-1111-111111111111', 'Kept', 'body')");
            context.Database.ExecuteSqlRaw("INSERT INTO \"SchemaInfo\" (\"Id\", \"Version\", \"CreatedAt\") VALUES (1, 5, '2026-12-01 00:00:00')");
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            var info = context.SchemaInfo.Single();
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, info.Version);
            Assert.Null(info.LibraryMarker);
            var skill = context.Skills.Single();
            Assert.Equal("Kept", skill.Name);
            Assert.Null(skill.Source);
            Assert.Null(skill.ImportedHash);
            Assert.Null(skill.Slug);
            context.LogSummaries.Add(new LogSummary { Contents = "s", CoveredFrom = DateTime.UtcNow, CoveredTo = DateTime.UtcNow });
            var project = new Project { Name = "P" };
            context.Projects.Add(project);
            context.Repos.Add(new Repo { Project = project, FolderName = "f", Missing = true });
            context.AgentSystems.Add(new AgentSystem { Name = "Claude Code", Executable = "claude", ResolvedPath = "/usr/local/bin/claude" });
            context.Standards.Add(new Standard { Name = "S", Slug = "s", Source = "bundled", ImportedHash = "abc" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.True(context.Repos.Single().Missing);
            Assert.Equal("/usr/local/bin/claude", context.AgentSystems.Single().ResolvedPath);
            Assert.Equal("bundled", context.Standards.Single().Source);
            Assert.NotNull(context.LogSummaries.Single().CoveredFrom);
        }
    }

    [Fact]
    public void UpgradeFrom6_AddsLastErrorColumns_AndKeepsRows()
    {
        using var directory = new TestDirectory();
        var at = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc).AddTicks(1230);
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE \"WorkItems\" DROP COLUMN \"LastErrorAt\"");
            context.Database.ExecuteSqlRaw("ALTER TABLE \"WorkItems\" DROP COLUMN \"LastErrorDismissedAt\"");
            context.Database.ExecuteSqlRaw("INSERT INTO \"WorkItems\" (\"Id\", \"Number\", \"Name\", \"System\", \"DateCreated\", \"Status\", \"AutomationLevel\", \"LastError\") "
                                           + "VALUES ('22222222-2222-2222-2222-222222222222', 1, 'Kept', 'AdHoc', '2026-12-01 00:00:00', 'Unapproved', 'None', 'old failure')");
            context.Database.ExecuteSqlRaw("INSERT INTO \"SchemaInfo\" (\"Id\", \"Version\", \"CreatedAt\") VALUES (1, 6, '2026-12-01 00:00:00')");
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var kept = context.WorkItems.Single();
            Assert.Equal("old failure", kept.LastError);
            Assert.Null(kept.LastErrorAt);
            Assert.Null(kept.LastErrorDismissedAt);
            kept.SetError("new failure", at);
            kept.DismissError(at);
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var item = context.WorkItems.Single();
            Assert.Equal(at, item.LastErrorAt);
            Assert.Equal(at, item.LastErrorDismissedAt);
            Assert.True(item.LastErrorDismissed);
        }
    }

    [Fact]
    public void UpgradeFrom7_AddsRepoCleanupColumns_AndKeepsRows()
    {
        using var directory = new TestDirectory();
        var featureId = Guid.NewGuid();
        var at = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        using (var context = directory.CreateContext())
        {
            var project = new Project { Name = "P" };
            var group = new RepoGroup { Name = "G", Path = "/g" };
            context.Projects.Add(project);
            context.RepoGroups.Add(group);
            context.SaveChanges();
            foreach (var column in new[] { "CleanupStatus", "CleanupError", "CleanupAt", "CleanupFeatureId" })
            {
                var dropColumn = $"ALTER TABLE \"Repos\" DROP COLUMN \"{column}\"";
                context.Database.ExecuteSqlRaw(dropColumn);
            }

            context.Database.ExecuteSqlRaw("INSERT INTO \"Repos\" (\"Id\", \"ProjectId\", \"RepoGroupId\", \"FolderName\", \"Missing\") VALUES ({0}, {1}, {2}, 'kept', 0)",
                Guid.NewGuid(), project.Id, group.Id);
            context.Database.ExecuteSqlRaw("INSERT INTO \"SchemaInfo\" (\"Id\", \"Version\", \"CreatedAt\") VALUES (1, 7, '2026-12-01 00:00:00')");
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var repo = context.Repos.Single();
            Assert.Equal("kept", repo.FolderName);
            Assert.Equal(RepoCleanupStatus.None, repo.CleanupStatus);
            Assert.Null(repo.CleanupError);
            Assert.Null(repo.CleanupAt);
            Assert.Null(repo.CleanupFeatureId);
            repo.CleanupStatus = RepoCleanupStatus.Failed;
            repo.CleanupError = "pull failed";
            repo.CleanupAt = at;
            repo.CleanupFeatureId = featureId;
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var repo = context.Repos.Single();
            Assert.Equal(RepoCleanupStatus.Failed, repo.CleanupStatus);
            Assert.Equal("pull failed", repo.CleanupError);
            Assert.Equal(at, repo.CleanupAt);
            Assert.Equal(featureId, repo.CleanupFeatureId);
        }
    }
}
