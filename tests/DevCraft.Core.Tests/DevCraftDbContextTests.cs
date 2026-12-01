using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

public class DevCraftDbContextTests
{
    [Fact]
    public void SaveAndReload_WorkItemWithFeaturesAndLogs_RoundTrips()
    {
        using var directory = new TestDirectory();
        var project = new Project { Name = "DevCraft", RemoteRepoUrl = "https://github.com/example/devcraft" };
        var workItem = new WorkItem
        {
            Name = "Version 2",
            Number = 1,
            System = WorkItemSystem.Jira,
            ExternalId = "PROJ-1",
            Status = WorkItemStatus.InProgress,
            AutomationLevel = AutomationLevel.Gated,
        };
        workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
        var feature = new Feature
        {
            Name = "Core",
            Description = "Core work",
            Status = FeatureStatus.Clarification,
            Project = project,
            WorkItem = workItem,
        };
        feature.Docs.Add(new FeatureDoc { Type = FileType.Analysis, Contents = "# Analysis" });
        feature.Logs.Add(new FeatureLog { Type = LogType.Block, Status = FeatureStatus.Clarification, Content = "Need input" });

        using (var context = directory.CreateContext())
        {
            context.Features.Add(feature);
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var loaded = context.Features
                .Include(f => f.Docs)
                .Include(f => f.Logs)
                .Include(f => f.WorkItem).ThenInclude(w => w.Projects)
                .Single();

            Assert.Equal(FeatureStatus.Clarification, loaded.Status);
            Assert.Equal("PROJ-1", loaded.WorkItem.ExternalId);
            Assert.True(loaded.WorkItem.Projects.Single().Writes);
            Assert.Equal(FileType.Analysis, loaded.Docs.Single().Type);
            Assert.Equal(LogType.Block, loaded.Logs.Single().Type);
            Assert.Null(loaded.Logs.Single().AgentProcessId);
        }
    }

    [Fact]
    public void Enums_AreStoredAsStrings()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        context.WorkItems.Add(new WorkItem { Name = "Item", Number = 1, Status = WorkItemStatus.Unapproved });
        context.SaveChanges();

        var connection = context.Database.GetDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Status, AutomationLevel FROM WorkItems";
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("Unapproved", reader.GetString(0));
        Assert.Equal("None", reader.GetString(1));
    }

    [Fact]
    public void EnsureCreated_RecordsSchemaVersion()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        DevCraft.Core.Data.DatabaseInitializer.Initialize(context);

        Assert.Equal(DevCraft.Core.Data.DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
    }
}
