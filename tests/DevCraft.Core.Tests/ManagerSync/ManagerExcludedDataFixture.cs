using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A database holding data that must never reach Manager: agents, runs, libraries, templates, situation data, people,
/// watchers, credentials and excluded fields of synced records. Every such value contains <see cref="Sentinel"/>, so
/// one search of a request body proves nothing leaked (TEST-082; meant to be shared with TEST-162 and TEST-167).
/// </summary>
internal static class ManagerExcludedDataFixture
{
    public const string Sentinel = "LEAK-7f3a";

    /// <summary>Values that are in synced fields but must be stripped before sending.</summary>
    public static readonly string[] Credentials = ["hunter2pw", "ghp_secretpat", "oauthsecretvalue"];

    public static ProjectTree Seed(ManagerSyncDb db)
    {
        var tree = db.AddTree("Shop", "https://alice:hunter2pw@github.com/o/shop.git", 1);
        var system = new AgentSystem { Name = $"sys {Sentinel}", Executable = $"/opt/{Sentinel}/claude", Arguments = Sentinel };
        var model = new AgentSystemModel { Name = Sentinel, Value = Sentinel, AgentSystemId = system.Id };
        var agent = new Agent { Name = $"agent {Sentinel}", SystemId = system.Id, ModelId = model.Id, PersonaPrompt = Sentinel };
        var reviewer = new ReviewAgent { Name = $"review {Sentinel}", SystemId = system.Id, ModelId = model.Id, PersonaPrompt = Sentinel };
        var skill = new Skill { Name = $"skill {Sentinel}", Content = Sentinel };
        var standard = new Standard { Name = $"standard {Sentinel}", Content = Sentinel };
        var architecture = new Architecture { Name = $"arch {Sentinel}", Content = Sentinel };
        var governance = new Governance { Name = $"gov {Sentinel}", Content = Sentinel };
        var group = new RepoGroup { Name = "Copies", Path = $"/Users/someone/{Sentinel}/copies" };

        db.Write(context =>
        {
            context.AgentSystems.Add(system);
            context.AgentSystemModels.Add(model);
            context.Agents.Add(agent);
            context.ReviewAgents.Add(reviewer);
            context.Skills.Add(skill);
            context.Standards.Add(standard);
            context.Architectures.Add(architecture);
            context.Governance.Add(governance);
            context.ProjectTemplates.Add(new ProjectTemplate { Name = $"template {Sentinel}", Content = Sentinel });
            context.ProjectStandards.Add(new ProjectStandard { ProjectId = tree.Project.Id, StandardId = standard.Id });
            context.ProjectArchitectures.Add(new ProjectArchitecture { ProjectId = tree.Project.Id, ArchitectureId = architecture.Id });
            context.ProjectGovernance.Add(new ProjectGovernance { ProjectId = tree.Project.Id, GovernanceId = governance.Id });
            context.AgentSkills.Add(new AgentSkill { AgentId = agent.Id, SkillId = skill.Id });
            context.AgentRuns.Add(new AgentRun { FeatureId = tree.Feature.Id, AgentId = agent.Id, ProcessId = 31337, WorkingDirectory = $"/tmp/{Sentinel}", Payload = Sentinel });
            context.People.Add(new Person { FirstName = Sentinel, LastName = Sentinel, EmailAddress = $"{Sentinel}@example.com" });
            context.SALogEntries.Add(new SALogEntry { Contents = Sentinel });
            context.LogSummaries.Add(new LogSummary { Contents = Sentinel });
            context.TrelloWatchers.Add(new TrelloWatcher { BoardId = Sentinel, BoardName = Sentinel, IntakeListName = Sentinel });
            context.TrelloCardFailures.Add(new TrelloCardFailure { CardId = Sentinel, Reason = Sentinel });
            context.RepoGroups.Add(group);

            var work = context.WorkItems.Single(w => w.Id == tree.WorkItem.Id);
            work.Dossier = Sentinel;
            work.InitPlan = Sentinel;
            work.ExternalUrl = "https://bob:ghp_secretpat@dev.azure.com/org/_workitems/1";
            work.LastError = "POST failed: access_token=oauthsecretvalue";

            var repo = context.Repos.Single(r => r.Id == tree.Repo.Id);
            repo.RepoGroupId = group.Id;
            repo.CleanupError = $"reset failed in /Users/{Sentinel}/shop";

            context.Features.Single(f => f.Id == tree.Feature.Id).PullRequestUrl = "https://carol:ghp_secretpat@github.com/o/shop/pull/1";

            var log = context.FeatureLogs.Single(l => l.Id == tree.Log.Id);
            log.AgentId = agent.Id;
            log.AgentProcessId = Sentinel;
            context.FeatureLogs.Add(new FeatureLog { FeatureId = tree.Feature.Id, Type = LogType.Comment, Status = FeatureStatus.Discovery, ReviewAgentId = reviewer.Id });
        });
        return tree;
    }
}
