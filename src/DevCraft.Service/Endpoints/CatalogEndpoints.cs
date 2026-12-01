using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// Projects, Repo Groups, Repos, Agent Manager, library and situational awareness (RG-1 to RG-3, RG-9, AG-1 to AG-9,
/// UI-2).
/// </summary>
public static class CatalogEndpoints
{
    public sealed record ProjectLinks(List<Guid>? StandardIds, List<Guid>? ArchitectureIds, List<Guid>? GovernanceIds);

    public sealed record AgentRequest(
        string? Name,
        Guid SystemId,
        Guid ModelId,
        Guid? ThinkingLevelId,
        string? PersonaPrompt,
        Guid? ProjectId,
        FeatureStatus? Status,
        bool Gated,
        bool? Active,
        List<Guid>? SkillIds,
        List<Guid>? GovernanceIds);

    public sealed record ValueRequest(string? Name, string? Value);

    public static void Map(WebApplication app)
    {
        MapProjects(app);
        MapCrud<RepoGroup>(app, "/api/repo-groups", db => db.RepoGroups, (target, source) =>
        {
            target.Name = source.Name;
            target.Path = source.Path;
            target.ForPrs = source.ForPrs;
            target.SortOrder = source.SortOrder;
        }, q => q.OrderBy(g => g.SortOrder).ThenBy(g => g.Name));
        MapCrud<Repo>(app, "/api/repos", db => db.Repos, (target, source) =>
        {
            target.ProjectId = source.ProjectId;
            target.RepoGroupId = source.RepoGroupId;
            target.FolderName = source.FolderName;
        }, q => q.OrderBy(r => r.FolderName));
        // Version 1 projects, repositories, features and their Work Items (DB-14 to DB-16).
        app.MapPost("/api/projects/import-v1", async (IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            var result = await coordinator.WithEngineAsync((_, db) =>
                new DevCraft.Core.Migration.V1ProjectImporter(db).Import(DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder()), CancellationToken.None);
            events.Publish("project");
            events.Publish("workitem");
            events.Publish("feature");
            return Results.Ok(result);
        });

        // Version 1 situational awareness from file storage (DB-17).
        app.MapPost("/api/situation/import-v1", async (IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = new DevCraft.Core.Migration.V1SituationImporter(db).Import(DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder());
            events.Publish("situation");
            return Results.Ok(result);
        });

        app.MapPost("/api/library/import-v1", async (IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = new DevCraft.Core.Library.V1LibraryImporter(db).Import(DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder());
            events.Publish("library");
            return Results.Ok(new
            {
                profileFolder = result.ProfileFolder,
                added = result.Added,
                skipped = result.Skipped,
                kinds = result.Kinds.Select(k => new { kind = k.Kind, added = k.Added, skipped = k.Skipped }),
                errors = result.Errors,
            });
        });
        MapLibrary<Skill>(app, "skills", db => db.Skills);
        MapLibrary<Standard>(app, "standards", db => db.Standards);
        MapLibrary<Architecture>(app, "architectures", db => db.Architectures);
        MapLibrary<Governance>(app, "governance", db => db.Governance);
        MapLibrary<ProjectTemplate>(app, "templates", db => db.ProjectTemplates);
        MapCrud<Person>(app, "/api/people", db => db.People, (target, source) =>
        {
            target.FirstName = source.FirstName;
            target.LastName = source.LastName;
            target.EmailAddress = source.EmailAddress;
            target.CellPhone = source.CellPhone;
            target.HomePhone = source.HomePhone;
            target.Company = source.Company;
            target.Division = source.Division;
            target.Role = source.Role;
            target.Relationship = source.Relationship;
            target.Active = source.Active;
            target.InactiveDate = source.InactiveDate;
        }, q => q.OrderBy(p => p.LastName).ThenBy(p => p.FirstName));
        MapCrud<SALogEntry>(app, "/api/sa-log", db => db.SALogEntries, (target, source) =>
        {
            target.LogDate = source.LogDate;
            target.Contents = source.Contents;
            target.ContextType = source.ContextType;
        }, q => q.OrderByDescending(e => e.LogDate));
        MapCrud<LogSummary>(app, "/api/summaries", db => db.LogSummaries, (target, source) =>
        {
            target.Contents = source.Contents;
            target.SummaryType = source.SummaryType;
        }, q => q.OrderByDescending(s => s.DateCreated));
        MapAgentSystems(app);
        MapAgents(app);
    }

    private static void MapProjects(WebApplication app)
    {
        MapCrud<Project>(app, "/api/projects", db => db.Projects, (target, source) =>
        {
            target.Name = source.Name;
            target.Description = source.Description;
            target.Architecture = source.Architecture ?? "";
            target.Discovery = source.Discovery;
            target.Theme = source.Theme;
            target.Design = source.Design;
            target.Standards = source.Standards;
            target.Model = source.Model;
            target.Governance = source.Governance;
            target.RemoteRepoUrl = source.RemoteRepoUrl ?? "";
        }, q => q.OrderBy(p => p.Name));

        app.MapGet("/api/projects/{id:guid}/links", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            return Results.Ok(new
            {
                standardIds = await db.ProjectStandards.Where(l => l.ProjectId == id).Select(l => l.StandardId).ToListAsync(),
                architectureIds = await db.ProjectArchitectures.Where(l => l.ProjectId == id).Select(l => l.ArchitectureId).ToListAsync(),
                governanceIds = await db.ProjectGovernance.Where(l => l.ProjectId == id).Select(l => l.GovernanceId).ToListAsync(),
            });
        });

        app.MapPut("/api/projects/{id:guid}/links", async (Guid id, ProjectLinks body, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            if (!await db.Projects.AnyAsync(p => p.Id == id))
            {
                return ApiResults.NotFound("Project");
            }

            db.ProjectStandards.RemoveRange(db.ProjectStandards.Where(l => l.ProjectId == id));
            db.ProjectArchitectures.RemoveRange(db.ProjectArchitectures.Where(l => l.ProjectId == id));
            db.ProjectGovernance.RemoveRange(db.ProjectGovernance.Where(l => l.ProjectId == id));
            db.ProjectStandards.AddRange((body.StandardIds ?? []).Distinct().Select(s => new ProjectStandard { ProjectId = id, StandardId = s }));
            db.ProjectArchitectures.AddRange((body.ArchitectureIds ?? []).Distinct().Select(a => new ProjectArchitecture { ProjectId = id, ArchitectureId = a }));
            db.ProjectGovernance.AddRange((body.GovernanceIds ?? []).Distinct().Select(g => new ProjectGovernance { ProjectId = id, GovernanceId = g }));
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    private static void MapLibrary<T>(WebApplication app, string kind, Func<DevCraftDbContext, DbSet<T>> set)
        where T : LibraryItem
    {
        MapCrud(app, $"/api/library/{kind}", set, (target, source) =>
        {
            target.Name = source.Name;
            target.Content = source.Content;
        }, q => q.OrderBy(i => i.Name));
    }

    private static void MapCrud<T>(
        WebApplication app,
        string route,
        Func<DevCraftDbContext, DbSet<T>> set,
        Action<T, T> apply,
        Func<IQueryable<T>, IQueryable<T>> order)
        where T : class
    {
        var group = app.MapGroup(route);
        group.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            return Results.Ok(await order(set(db).AsNoTracking()).ToListAsync());
        });
        group.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var entity = await set(db).FindAsync(id);
            return entity is null ? ApiResults.NotFound(typeof(T).Name) : Results.Ok(entity);
        });
        group.MapPost("", async (T body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var entity = Activator.CreateInstance<T>();
            apply(entity, body);
            set(db).Add(entity);
            await db.SaveChangesAsync();
            events.Publish(typeof(T).Name.ToLowerInvariant());
            return Results.Ok(entity);
        });
        group.MapPut("/{id:guid}", async (Guid id, T body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var entity = await set(db).FindAsync(id);
            if (entity is null)
            {
                return ApiResults.NotFound(typeof(T).Name);
            }

            apply(entity, body);
            await db.SaveChangesAsync();
            events.Publish(typeof(T).Name.ToLowerInvariant());
            return Results.Ok(entity);
        });
        group.MapDelete("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var entity = await set(db).FindAsync(id);
            if (entity is null)
            {
                return ApiResults.NotFound(typeof(T).Name);
            }

            set(db).Remove(entity);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return Results.Conflict(new { error = $"This {typeof(T).Name} is in use and cannot be deleted." });
            }

            events.Publish(typeof(T).Name.ToLowerInvariant());
            return Results.Ok(new { ok = true });
        });
    }

    private static void MapAgentSystems(WebApplication app)
    {
        var systems = app.MapGroup("/api/agent-systems");
        systems.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var list = await db.AgentSystems.AsNoTracking().Include(s => s.Models).Include(s => s.ThinkingLevels).OrderBy(s => s.Name).ToListAsync();
            return Results.Ok(list.Select(s => new
            {
                s.Id,
                s.Name,
                s.Executable,
                s.Arguments,
                s.InteractiveArguments,
                s.ModelArg,
                s.ThinkingLevelArg,
                s.Version,
                s.Active,
                models = s.Models.OrderBy(m => m.Name).Select(m => new { m.Id, m.Name, m.Value, m.Active, m.AddedByOperator }),
                thinkingLevels = s.ThinkingLevels.Select(t => new { t.Id, t.Name, t.Value, t.Active, t.AddedByOperator }),
            }));
        });

        systems.MapPut("/{id:guid}", async (Guid id, AgentSystem body, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var system = await db.AgentSystems.FindAsync(id);
            if (system is null)
            {
                return ApiResults.NotFound("Agent system");
            }

            system.Name = body.Name;
            system.Executable = body.Executable;
            system.Arguments = body.Arguments;
            system.InteractiveArguments = body.InteractiveArguments ?? "";
            system.ModelArg = body.ModelArg;
            system.ThinkingLevelArg = body.ThinkingLevelArg;
            system.Active = body.Active;
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        systems.MapPost("/{id:guid}/models", async (Guid id, ValueRequest body, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            if (string.IsNullOrWhiteSpace(body.Value))
            {
                return ApiResults.Bad("A value is required.");
            }

            await using var db = await factory.CreateDbContextAsync();
            var model = new AgentSystemModel { AgentSystemId = id, Name = body.Name ?? body.Value, Value = body.Value, AddedByOperator = true };
            db.AgentSystemModels.Add(model);
            await db.SaveChangesAsync();
            return Results.Ok(new { model.Id });
        });

        systems.MapPost("/{id:guid}/levels", async (Guid id, ValueRequest body, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            if (string.IsNullOrWhiteSpace(body.Value))
            {
                return ApiResults.Bad("A value is required.");
            }

            await using var db = await factory.CreateDbContextAsync();
            var level = new AgentThinkingLevel { AgentSystemId = id, Name = body.Name ?? body.Value, Value = body.Value, AddedByOperator = true };
            db.AgentThinkingLevels.Add(level);
            await db.SaveChangesAsync();
            return Results.Ok(new { level.Id });
        });

        systems.MapPost("/scan", async (IDbContextFactory<DevCraftDbContext> factory, IShellRunner shell, ServiceEnvironment environment, AutomationOptions options) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = await new AgentSystemScanner(db, shell).ScanAsync(environment.DataFolder);
            BuiltInDefaults.Apply(db, environment, options);
            DefaultAgentSeeder.Seed(db, options.BuiltInAgents);
            return Results.Ok(result);
        });
    }

    private static void MapAgents(WebApplication app)
    {
        MapAgentGroup<Agent>(app, "/api/agents", db => db.Agents, async (db, agent, body) =>
        {
            agent.Status = body.Status ?? agent.Status;
            agent.Gated = body.Gated;
            db.AgentSkills.RemoveRange(db.AgentSkills.Where(s => s.AgentId == agent.Id));
            db.AgentGovernance.RemoveRange(db.AgentGovernance.Where(g => g.AgentId == agent.Id));
            await db.SaveChangesAsync();
            db.AgentSkills.AddRange((body.SkillIds ?? []).Distinct().Select(s => new AgentSkill { AgentId = agent.Id, SkillId = s }));
            db.AgentGovernance.AddRange((body.GovernanceIds ?? []).Distinct().Select(g => new AgentGovernance { AgentId = agent.Id, GovernanceId = g }));
        }, async (db, id) => new
        {
            skillIds = await db.AgentSkills.Where(s => s.AgentId == id).Select(s => s.SkillId).ToListAsync(),
            governanceIds = await db.AgentGovernance.Where(g => g.AgentId == id).Select(g => g.GovernanceId).ToListAsync(),
        });

        MapAgentGroup<ReviewAgent>(app, "/api/review-agents", db => db.ReviewAgents, async (db, agent, body) =>
        {
            agent.Active = body.Active ?? agent.Active;
            db.ReviewAgentSkills.RemoveRange(db.ReviewAgentSkills.Where(s => s.ReviewAgentId == agent.Id));
            db.ReviewAgentGovernance.RemoveRange(db.ReviewAgentGovernance.Where(g => g.ReviewAgentId == agent.Id));
            await db.SaveChangesAsync();
            db.ReviewAgentSkills.AddRange((body.SkillIds ?? []).Distinct().Select(s => new ReviewAgentSkill { ReviewAgentId = agent.Id, SkillId = s }));
            db.ReviewAgentGovernance.AddRange((body.GovernanceIds ?? []).Distinct().Select(g => new ReviewAgentGovernance { ReviewAgentId = agent.Id, GovernanceId = g }));
        }, async (db, id) => new
        {
            skillIds = await db.ReviewAgentSkills.Where(s => s.ReviewAgentId == id).Select(s => s.SkillId).ToListAsync(),
            governanceIds = await db.ReviewAgentGovernance.Where(g => g.ReviewAgentId == id).Select(g => g.GovernanceId).ToListAsync(),
        });
    }

    private static void MapAgentGroup<T>(
        WebApplication app,
        string route,
        Func<DevCraftDbContext, DbSet<T>> set,
        Func<DevCraftDbContext, T, AgentRequest, Task> applyExtra,
        Func<DevCraftDbContext, Guid, Task<object>> links)
        where T : AgentBase, new()
    {
        var group = app.MapGroup(route);
        group.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var list = await set(db).AsNoTracking().Include(a => a.System).Include(a => a.Model).Include(a => a.ThinkingLevel).Include(a => a.Project)
                .OrderBy(a => a.Name).ToListAsync();
            var result = new List<object>();
            foreach (var agent in list)
            {
                result.Add(new
                {
                    agent = Describe(agent),
                    links = await links(db, agent.Id),
                });
            }

            return Results.Ok(result);
        });

        async Task<IResult> Save(Guid? id, AgentRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events)
        {
            if (string.IsNullOrWhiteSpace(body.Name))
            {
                return ApiResults.Bad("A name is required.");
            }

            await using var db = await factory.CreateDbContextAsync();
            T? agent;
            if (id is null)
            {
                agent = new T();
                set(db).Add(agent);
            }
            else
            {
                agent = await set(db).FindAsync(id.Value);
                if (agent is null)
                {
                    return ApiResults.NotFound("Agent");
                }
            }

            agent.Name = body.Name.Trim();
            agent.SystemId = body.SystemId;
            agent.ModelId = body.ModelId;
            agent.ThinkingLevelId = body.ThinkingLevelId;
            agent.PersonaPrompt = body.PersonaPrompt ?? "";
            agent.ProjectId = body.ProjectId;
            await db.SaveChangesAsync();
            await applyExtra(db, agent, body);
            await db.SaveChangesAsync();
            events.Publish("agent", agent.Id);
            return Results.Ok(new { agent.Id });
        }

        group.MapPost("", (AgentRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) => Save(null, body, factory, events));
        group.MapPut("/{id:guid}", (Guid id, AgentRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) => Save(id, body, factory, events));
        group.MapDelete("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var agent = await set(db).FindAsync(id);
            if (agent is null)
            {
                return ApiResults.NotFound("Agent");
            }

            set(db).Remove(agent);
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });
    }

    private static object Describe(AgentBase agent) => new
    {
        agent.Id,
        agent.Name,
        agent.SystemId,
        system = agent.System.Name,
        agent.ModelId,
        model = agent.Model.Name,
        agent.ThinkingLevelId,
        thinkingLevel = agent.ThinkingLevel?.Name,
        agent.PersonaPrompt,
        agent.ProjectId,
        project = agent.Project?.Name,
        status = (agent as Agent)?.Status,
        gated = (agent as Agent)?.Gated,
        active = (agent as ReviewAgent)?.Active,
    };
}

/// <summary>Sets the built-in agents setting to the first system found when it is empty (OQ-21).</summary>
public static class BuiltInDefaults
{
    public static void Apply(DevCraftDbContext db, ServiceEnvironment environment, AutomationOptions options)
    {
        var config = environment.Config;
        if (!string.IsNullOrWhiteSpace(config.BuiltInAgents.System))
        {
            return;
        }

        var system = db.AgentSystems.Include(s => s.Models).Include(s => s.ThinkingLevels).Where(s => s.Active).OrderBy(s => s.Name).FirstOrDefault();
        var models = system?.Models.Where(m => m.Active).ToList() ?? [];
        var model = models.FirstOrDefault(m => m.Value == "sonnet") ?? models.OrderBy(m => m.Name).FirstOrDefault();
        if (system is null || model is null)
        {
            return;
        }

        config.BuiltInAgents.System = system.Name;
        config.BuiltInAgents.Model = model.Value;
        config.BuiltInAgents.ThinkingLevel = system.ThinkingLevels.FirstOrDefault(t => t.Value == "medium")?.Value ?? "";
        environment.SaveConfig(config);
        options.BuiltInAgents = new BuiltInAgentChoice(system.Name, model.Value,
            string.IsNullOrWhiteSpace(config.BuiltInAgents.ThinkingLevel) ? null : config.BuiltInAgents.ThinkingLevel);
    }
}
