using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>
/// The legacy <c>/context</c> JSON, captured on the untouched base before the bounded read paths were added (WI-8 TASK-004,
/// TEST-412). The new endpoints must leave it exactly as it was.
/// </summary>
[Collection("Service")]
public sealed class FeatureContextSnapshotTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public FeatureContextSnapshotTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task ContextJsonUnchanged()
    {
        var featureId = Seed();
        var client = _factory.Authorized();

        var context = await client.GetStringAsync($"/api/features/{featureId}/context");

        JsonSnapshot.AssertMatches("feature-context", context);
    }

    private Guid Seed() => _factory.WithDb(db =>
    {
        var at = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var project = new Project { Name = "Context Snapshot Project", RemoteRepoUrl = "https://example.test/ctx", Architecture = "# Arch", Standards = "Project standards" };
        var workItem = new WorkItem
        {
            Name = "Context Snapshot Item",
            Number = 901,
            ExternalId = "CTX1",
            Status = WorkItemStatus.InProgress,
            AutomationLevel = AutomationLevel.Gated,
            System = WorkItemSystem.Trello,
            ExternalUrl = "https://trello.test/c/CTX1",
            Description = "Item description",
            AcceptanceCriteria = "- [ ] works",
            Dossier = "# Dossier",
            DateCreated = at,
        };
        workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
        var feature = new Feature
        {
            Name = "Context Snapshot Feature",
            Status = FeatureStatus.Implementation,
            Project = project,
            WorkItem = workItem,
            Branch = "feature/ctx",
            StatusChangedAt = at,
            StartDate = at,
            Description = "Context description",
        };
        feature.Docs.Add(new FeatureDoc { Type = FileType.Spec, Contents = "# Spec" });
        feature.Docs.Add(new FeatureDoc { Type = FileType.Tasks, Contents = "# Tasks" });
        feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "Operator note", LogDate = at });
        feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "Remote <<<ask>>>", LogDate = at.AddMinutes(1), Origin = LogAuthor.ManagerOrigin });
        db.Features.Add(feature);

        var shared = new Governance { Name = "Shared governance", Content = "Shared rule." };
        db.ProjectStandards.Add(new ProjectStandard { Project = project, Standard = new Standard { Name = "Ctx standard", Content = "Use records." } });
        db.ProjectArchitectures.Add(new ProjectArchitecture { Project = project, Architecture = new Architecture { Name = "Ctx architecture", Content = "Layers." } });
        db.ProjectGovernance.Add(new ProjectGovernance { Project = project, Governance = shared });
        var system = new AgentSystem { Name = "Ctx system", Executable = "claude" };
        var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
        var agent = new Agent { Name = "Ctx implementer", System = system, Model = model, Status = FeatureStatus.Implementation, Project = project };
        agent.Skills.Add(new AgentSkill { Skill = new Skill { Name = "Ctx skill", Content = "Do TDD." } });
        agent.GovernanceItems.Add(new AgentGovernance { Governance = shared });
        agent.GovernanceItems.Add(new AgentGovernance { Governance = new Governance { Name = "Agent governance", Content = "Agent rule." } });
        db.Agents.Add(agent);
        db.SaveChanges();
        return feature.Id;
    });
}
