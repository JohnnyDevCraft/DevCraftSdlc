using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Fixtures;

/// <summary>A Feature with documents, Project documents and linked library, for the manifest tests.</summary>
public static class ManifestSeed
{
    public sealed record Seeded(Guid FeatureId, Guid WorkItemId, Guid ProjectId, Guid AgentId, Guid ReviewAgentId, Guid BlockedAgentId);

    public static Seeded Full(ServiceFactory factory, string? description = null, string? acceptance = null, string? dossier = null, FeatureStatus status = FeatureStatus.Implementation)
    {
        return factory.WithDb(db =>
        {
            var tag = Guid.NewGuid().ToString("N")[..6];
            var system = new AgentSystem { Name = "Sys" + tag, Executable = "claude", Arguments = "-p" };
            var model = new AgentSystemModel { AgentSystem = system, Value = "m" };
            db.AgentSystems.Add(system);
            var project = new Project
            {
                Name = "M" + tag, RemoteRepoUrl = "https://example.test/m", Description = "Project description " + tag,
                Architecture = "# Architecture " + tag, Discovery = "# Discovery", Theme = "# Theme", Design = "# Design",
                Standards = "# Standards", Model = "# Model", Governance = "# Governance",
            };
            var workItem = new WorkItem
            {
                Name = "Manifest item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress,
                Description = "Work item description", RepoSteps = "1. run", AcceptanceCriteria = acceptance ?? "AC: works",
                Dossier = dossier ?? "# Dossier " + tag, ExternalId = "EXT-" + tag, ExternalUrl = "https://trello.test/" + tag,
            };
            var feature = new Feature { Name = "Manifest feature " + tag, Description = description ?? "Feature description", Status = status, Project = project, WorkItem = workItem, Iteration = 1 };
            feature.Docs.Add(new FeatureDoc { Type = FileType.Spec, Contents = "# Spec " + tag });
            feature.Docs.Add(new FeatureDoc { Type = FileType.Tasks, Contents = "# Tasks " + tag });
            db.Features.Add(feature);
            db.Features.Add(new Feature { Name = "Sibling " + tag, Status = FeatureStatus.Discovery, Project = project, WorkItem = workItem });

            var standard = new Standard { Name = "C# standard " + tag, Content = "Use nullable." };
            var architecture = new Architecture { Name = "Clean " + tag, Content = "Layers." };
            var projectRule = new Governance { Name = "Rules " + tag, Content = "Project rule text" };
            var agentRule = new Governance { Name = "Rules " + tag, Content = "Agent rule text, same name" };
            var reviewRule = new Governance { Name = "Review rules " + tag, Content = "Review rule" };
            var implSkill = new Skill { Name = "Impl skill " + tag, Content = "Implement well." };
            var reviewSkill = new Skill { Name = "Review skill " + tag, Content = "Review well." };
            var blockedSkill = new Skill { Name = "Blocked skill " + tag, Content = "Unblock well." };
            db.ProjectStandards.Add(new ProjectStandard { Project = project, Standard = standard });
            db.ProjectArchitectures.Add(new ProjectArchitecture { Project = project, Architecture = architecture });
            db.ProjectGovernance.Add(new ProjectGovernance { Project = project, Governance = projectRule });

            var agent = new Agent { Name = "Impl " + tag, Status = FeatureStatus.Implementation, System = system, Model = model, Project = project, PersonaPrompt = "p" };
            var blocked = new Agent { Name = "Blocked " + tag, Status = FeatureStatus.Blocked, System = system, Model = model, Project = project, PersonaPrompt = "p" };
            var reviewer = new ReviewAgent { Name = "Reviewer " + tag, System = system, Model = model, Project = project, PersonaPrompt = "p" };
            db.Agents.AddRange(agent, blocked);
            db.ReviewAgents.Add(reviewer);
            db.AgentSkills.Add(new AgentSkill { Agent = agent, Skill = implSkill });
            db.AgentGovernance.Add(new AgentGovernance { Agent = agent, Governance = agentRule });
            db.AgentSkills.Add(new AgentSkill { Agent = blocked, Skill = blockedSkill });
            db.ReviewAgentSkills.Add(new ReviewAgentSkill { ReviewAgent = reviewer, Skill = reviewSkill });
            db.ReviewAgentGovernance.Add(new ReviewAgentGovernance { ReviewAgent = reviewer, Governance = reviewRule });
            db.SaveChanges();
            return new Seeded(feature.Id, workItem.Id, project.Id, agent.Id, reviewer.Id, blocked.Id);
        });
    }

    public static Guid Run(ServiceFactory factory, Guid featureId, AgentRunKind kind, Guid? agentId = null, Guid? reviewAgentId = null, FeatureStatus? status = null) =>
        factory.WithDb(db =>
        {
            var run = new AgentRun { Kind = kind, FeatureId = featureId, AgentId = agentId, ReviewAgentId = reviewAgentId, Status = status ?? db.Features.Single(f => f.Id == featureId).Status };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return run.Id;
        });
}
