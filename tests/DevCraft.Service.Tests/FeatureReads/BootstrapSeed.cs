using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>A Feature with work item text, docs, linked library items, an implementer and a review agent.</summary>
public sealed record BootstrapSeed(Guid FeatureId, Guid ProjectId, Guid AgentId, Guid ReviewAgentId, Guid SpecDocId, Guid ReviewSkillId, Guid ReviewGovernanceId, Guid UnlinkedStandardId)
{
    public static BootstrapSeed Create(ServiceFactory factory, string? dossier = null, string? docContent = null, int docCount = 2) =>
        factory.WithDb(db =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var project = new Project { Name = "Boot " + suffix, RemoteRepoUrl = "https://example.test/" + suffix, Architecture = "# Arch", Standards = "Project standards text" };
            var item = new WorkItem
            {
                Name = "Boot item " + suffix,
                Number = Random.Shared.Next(100_000, 900_000),
                Status = WorkItemStatus.InProgress,
                Description = "Short description.",
                AcceptanceCriteria = "- [ ] passes",
                Dossier = dossier ?? "# Small dossier",
                ExternalUrl = "https://trello.test/c/" + suffix,
                ExternalId = suffix,
                System = WorkItemSystem.Trello,
            };
            item.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            var feature = new Feature { Name = "Boot feature " + suffix, Status = FeatureStatus.Implementation, Project = project, WorkItem = item, Branch = "feature/" + suffix };
            var types = new[] { FileType.Spec, FileType.Tasks, FileType.Research, FileType.Analysis, FileType.Results };
            for (var i = 0; i < docCount; i++)
            {
                feature.Docs.Add(new FeatureDoc { Type = types[i % types.Length], FileName = i >= types.Length ? $"extra-{i}.md" : null, Contents = docContent ?? $"# Doc {i}" });
            }

            feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "First note", LogDate = FeatureSeed.Base });
            db.Features.Add(feature);

            var shared = new Governance { Name = "Shared gov " + suffix, Content = "Shared." };
            db.ProjectStandards.Add(new ProjectStandard { Project = project, Standard = new Standard { Name = "Std " + suffix, Content = "Use records." } });
            db.ProjectArchitectures.Add(new ProjectArchitecture { Project = project, Architecture = new Architecture { Name = "Arch " + suffix, Content = "Layers." } });
            db.ProjectGovernance.Add(new ProjectGovernance { Project = project, Governance = shared });
            var unlinked = new Standard { Name = "Unlinked " + suffix, Content = "Not for this project." };
            db.Standards.Add(unlinked);

            var system = new AgentSystem { Name = "Sys " + suffix, Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            var agent = new Agent { Name = "Implementer " + suffix, System = system, Model = model, Status = FeatureStatus.Implementation, Project = project };
            agent.Skills.Add(new AgentSkill { Skill = new Skill { Name = "Impl skill " + suffix, Content = "TDD." } });
            agent.GovernanceItems.Add(new AgentGovernance { Governance = shared });
            agent.GovernanceItems.Add(new AgentGovernance { Governance = new Governance { Name = "Agent gov " + suffix, Content = "Agent rule." } });
            db.Agents.Add(agent);

            var reviewSkill = new Skill { Name = "Review skill " + suffix, Content = "Review carefully." };
            var reviewGovernance = new Governance { Name = "Review gov " + suffix, Content = "Review rule." };
            var review = new ReviewAgent { Name = "Reviewer " + suffix, System = system, Model = model, Project = project };
            review.Skills.Add(new ReviewAgentSkill { Skill = reviewSkill });
            review.GovernanceItems.Add(new ReviewAgentGovernance { Governance = reviewGovernance });
            db.ReviewAgents.Add(review);
            db.SaveChanges();
            return new BootstrapSeed(feature.Id, project.Id, agent.Id, review.Id, feature.Docs[0].Id, reviewSkill.Id, reviewGovernance.Id, unlinked.Id);
        });

    public Guid AddRun(ServiceFactory factory, AgentRunKind kind, bool active = true, bool review = false) =>
        factory.WithDb(db =>
        {
            var run = new AgentRun
            {
                Kind = kind,
                FeatureId = FeatureId,
                AgentId = review ? null : AgentId,
                ReviewAgentId = review ? ReviewAgentId : null,
                Status = review ? FeatureStatus.Approval : FeatureStatus.Implementation,
                StartedAt = FeatureSeed.Base.AddHours(1),
                EndedAt = active ? null : FeatureSeed.Base.AddHours(2),
            };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return run.Id;
        });
}
