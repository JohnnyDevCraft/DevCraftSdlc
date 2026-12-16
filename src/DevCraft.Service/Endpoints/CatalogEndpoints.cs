using DevCraft.Core.Api.Contracts;
using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// Projects, Repo Groups, Repos, Agent Manager, library and situational awareness (RG-1 to RG-3, RG-9, AG-1 to AG-9,
/// UI-2).
/// </summary>
public static class CatalogEndpoints
{

    public static void Map(WebApplication app)
    {
        MapProjects(app);
        MapCrud<RepoGroup>(app, "/api/repo-groups", db => db.RepoGroups, (target, source) =>
        {
            target.Name = source.Name;
            target.Path = source.Path;
            target.ForPrs = source.ForPrs;
            target.SortOrder = source.SortOrder;
        }, q => q.OrderBy(g => g.SortOrder).ThenBy(g => g.Name), created: async (db, group, services) =>
        {
            // A new group is scanned at once and the report returned with it (R7.1, TASK-029).
            var scan = await ScanRepoGroupAsync(db, group.Id, services);
            return new { group, scan };
        });
        app.MapPost("/api/repo-groups/{id:guid}/rescan", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, IServiceProvider services) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            if (!await db.RepoGroups.AnyAsync(g => g.Id == id))
            {
                return ApiResults.NotFound(nameof(RepoGroup));
            }

            return Results.Ok(await ScanRepoGroupAsync(db, id, services));
        });
        MapRepoGroupLock(app);
        // The group's copies with live Git state and holders (Req 21-22). Read-only, outside the gate; never clones.
        app.MapGet("/api/repo-groups/{id:guid}/details", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, IGitInspector git, AutomationOptions options, ReviewFolders folders) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var details = new RepoGroupDetails(db, git, options.BaseBranch, folders).Build(id);
            return details is null ? ApiResults.NotFound(nameof(RepoGroup)) : Results.Ok(details);
        });
        MapRepoReset(app);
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
            {
                // Imported statuses are history: DevCraft Announce speaks none of them (WI-140 Analysis A5).
                db.ChangeScope = new DevCraft.Core.Announce.ChangeScope(DevCraft.Core.Announce.AnnounceOrigin.Silent);
                return new DevCraft.Core.Migration.V1ProjectImporter(db).Import(DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder());
            }, CancellationToken.None);
            events.Publish("project");
            events.Publish("workitem");
            events.Publish("feature");
            return Results.Ok(result);
        });

        // Version 1 situational awareness from file storage (DB-17); orphan counts use the configured scale (TASK-073).
        app.MapPost("/api/situation/import-v1", async (IDbContextFactory<DevCraftDbContext> factory, EventHub events, ServiceEnvironment environment) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = new DevCraft.Core.Migration.V1SituationImporter(db)
                .Import(DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder(), environment.Config.Situation.Scale);
            events.Publish("situation");
            return Results.Ok(result);
        });

        // No body imports the default profile as before; a {folder} body imports a chosen .devcraft folder under its
        // own source (R6.4, TASK-066). File contents are never logged (AN-28).
        app.MapPost("/api/library/import-v1", async (LibraryFolderImportRequest? body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            string? folder = null;
            if (body is not null)
            {
                folder = DevCraft.Core.Library.V1LibraryImporter.ResolveChosenFolder(body.Folder, out var invalid);
                if (folder is null)
                {
                    return ApiResults.Bad(invalid!);
                }
            }

            await using var db = await factory.CreateDbContextAsync();
            var importer = new DevCraft.Core.Library.V1LibraryImporter(db);
            var result = folder is null ? importer.Import(DevCraft.Core.Library.V1LibraryImporter.DefaultProfileFolder()) : importer.ImportChosen(folder);
            events.Publish("library");
            return Results.Ok(new
            {
                source = result.Source,
                profileFolder = result.ProfileFolder,
                added = result.Added,
                skipped = result.Skipped,
                updated = result.Updated,
                unchanged = result.Unchanged,
                locallyModified = result.LocallyModified,
                failed = result.Failed,
                kinds = result.Kinds.Select(k => new
                {
                    kind = k.Kind, added = k.Added, skipped = k.Skipped, updated = k.Updated, unchanged = k.Unchanged,
                    locallyModified = k.LocallyModified, failed = k.Failed,
                }),
                errors = result.Errors,
                items = result.Items,
            });
        });
        app.MapPost("/api/library/import-repo", async (LibraryRepoImportRequest body, IDbContextFactory<DevCraftDbContext> factory,
            DevCraft.Core.Library.ILibraryRepoFetcher fetcher, DevCraft.Core.Logging.IServiceActivityLog log, EventHub events, CancellationToken cancellationToken) =>
        {
            if (DevCraft.Core.Library.GitHubLibraryFetcher.Validate(body.Url, out var invalid) is null)
            {
                return ApiResults.Bad(invalid!);
            }

            using var scope = log.Begin("Library", "import-repo", $"Importing the library from {body.Url}");
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            DevCraft.Core.Library.LibraryFetchResult<DevCraft.Core.Library.LibraryImportReport> fetched;
            try
            {
                fetched = await fetcher.WithRepoAsync(body.Url!, folder =>
                    new DevCraft.Core.Library.LibraryCatalogImporter(db).Import(folder, DevCraft.Core.Library.GitHubLibraryFetcher.Validate(body.Url, out _)!), cancellationToken);
            }
            catch (System.Text.Json.JsonException exception)
            {
                // A malformed catalog is the repository's fault, not the service's: 400 with the reason (TASK-067).
                var reason = $"The repository's catalog.json could not be read: {exception.Message}";
                scope.Complete($"Library import from {body.Url} failed: {reason}", LogLevel.Error);
                return ApiResults.Bad(reason);
            }

            if (!fetched.Ok)
            {
                scope.Complete($"Library import from {body.Url} failed: {fetched.Error}", LogLevel.Error);
                return ApiResults.Bad(fetched.Error!);
            }

            var report = fetched.Value!;
            scope.Complete($"Library import from {report.Source}: {report.Summary()}.", report.Failed > 0 ? LogLevel.Warning : LogLevel.Information);
            events.Publish("library");
            return Results.Ok(new
            {
                source = report.Source,
                fromCatalog = report.FromCatalog,
                added = report.Added,
                updated = report.Updated,
                unchanged = report.Unchanged,
                locallyModified = report.LocallyModified,
                failed = report.Failed,
                kinds = report.Kinds,
                items = report.Items,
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
            target.LogDate = source.LogDate.Kind == DateTimeKind.Local ? source.LogDate.ToUniversalTime() : DateTime.SpecifyKind(source.LogDate, DateTimeKind.Utc);
            target.Contents = source.Contents.Trim();
            target.ContextType = source.ContextType;
        }, q => q.OrderByDescending(e => e.LogDate),
            validate: e => string.IsNullOrWhiteSpace(e.Contents) ? "contents is required." : null,
            filter: (q, query) => SituationFilters.LogEntries(q, query));
        MapCrud<LogSummary>(app, "/api/summaries", db => db.LogSummaries, (target, source) =>
        {
            target.Contents = source.Contents;
            target.SummaryType = source.SummaryType;
        }, q => q.OrderByDescending(s => s.DateCreated), filter: (q, query) => SituationFilters.Summaries(q, query));
        MapSituation(app);
        MapAgentSystems(app);
        MapAgents(app);
    }

    /// <summary>
    /// Reset Repository and Retry cleanup for one working copy (Spec D, Req 15-20). The preview only reads; the two commands
    /// run entirely inside the tick gate so the allocator never sees a copy mid-reset.
    /// </summary>
    private static void MapRepoReset(WebApplication app)
    {
        app.MapGet("/api/repos/{id:guid}/reset-preview", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, IGitInspector git, AutomationOptions options, ReviewFolders folders) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var preview = new WorkingCopyReset(db, git, options.BaseBranch, SystemClock.Instance, _ => { }, folders).Preview(id);
            return preview is null ? ApiResults.NotFound(nameof(Repo)) : Results.Ok(preview);
        });
        app.MapPost("/api/repos/{id:guid}/reset", async (Guid id, RepoResetRequest? body, TickCoordinator coordinator, EventHub events, IGitInspector git, AutomationOptions options, ReviewFolders folders) =>
        {
            var outcome = await coordinator.WithEngineAsync((engine, db) =>
            {
                if (!db.Repos.Any(r => r.Id == id))
                {
                    return null;
                }

                var reset = new WorkingCopyReset(db, git, options.BaseBranch, SystemClock.Instance, featureId => engine.StopRuns(featureId, null), folders);
                var result = reset.Reset(id, body?.Confirmed == true, body?.ExpectedFeatureIds);
                engine.LogCleanupChanges(reset.Report);
                return new RepoCommandOutcome(result, reset.Changed);
            }, CancellationToken.None);
            return RepoChanged(id, outcome, coordinator, events);
        });
        app.MapPost("/api/repos/{id:guid}/cleanup/retry", async (Guid id, TickCoordinator coordinator, EventHub events, IGitInspector git, AutomationOptions options, ReviewFolders folders) =>
        {
            var outcome = await coordinator.WithEngineAsync((engine, db) =>
            {
                if (!db.Repos.Any(r => r.Id == id))
                {
                    return null;
                }

                var reset = new WorkingCopyReset(db, git, options.BaseBranch, SystemClock.Instance, _ => { }, folders);
                var result = reset.Retry(id);
                engine.LogCleanupChanges(reset.Report);
                return new RepoCommandOutcome(result, reset.Changed);
            }, CancellationToken.None);
            return RepoChanged(id, outcome, coordinator, events);
        });
        // Update from remote (Beta 12 R4.6): fast-forward only, inside the gate so the allocator never sees it mid-pull.
        app.MapPost("/api/repos/{id:guid}/update", async (Guid id, TickCoordinator coordinator, EventHub events, IGitInspector git, AutomationOptions options, ReviewFolders folders) =>
        {
            var outcome = await coordinator.WithEngineAsync((_, db) =>
            {
                if (!db.Repos.Any(r => r.Id == id))
                {
                    return null;
                }

                var reset = new WorkingCopyReset(db, git, options.BaseBranch, SystemClock.Instance, _ => { }, folders);
                var result = reset.UpdateFromRemote(id);
                return new RepoCommandOutcome(result, reset.Changed);
            }, CancellationToken.None);
            return RepoChanged(id, outcome, coordinator, events);
        });
    }

    /// <summary>
    /// Lock / Unlock Repo Group (WI-143 R4.2, R4.3, R4.9): the operator's manual hold. Both run inside the tick gate, so a
    /// lock waits for a tick that is choosing a group and every later tick sees it. Idempotent; neither touches copies,
    /// holders, branches or runs, and unlock never assigns by itself (the next tick does).
    /// </summary>
    private static void MapRepoGroupLock(WebApplication app)
    {
        app.MapPost("/api/repo-groups/{id:guid}/lock", async (Guid id, RepoGroupLockRequest? body, TickCoordinator coordinator, EventHub events, IServiceActivityLog log) =>
            await SetLockAsync(id, true, body?.Note, coordinator, events, log));
        app.MapPost("/api/repo-groups/{id:guid}/unlock", async (Guid id, TickCoordinator coordinator, EventHub events, IServiceActivityLog log) =>
            await SetLockAsync(id, false, null, coordinator, events, log));
    }

    private static async Task<IResult> SetLockAsync(Guid id, bool locked, string? note, TickCoordinator coordinator, EventHub events, IServiceActivityLog log)
    {
        var author = DevCraft.Core.Workflow.LogAuthor.Operator.DisplayName;
        var changed = false;
        var group = await coordinator.WithEngineAsync((_, db) =>
        {
            var group = db.RepoGroups.FirstOrDefault(g => g.Id == id);
            if (group is null)
            {
                return null;
            }

            var before = (group.IsLocked, group.LockNote);
            if (locked)
            {
                group.LockedAt = group.IsLocked ? group.LockedAt : DateTime.UtcNow;
                group.IsLocked = true;
                group.LockNote = string.IsNullOrWhiteSpace(note) ? group.LockNote : note.Trim();
            }
            else
            {
                group.IsLocked = false;
                group.LockedAt = null;
                group.LockNote = null;
            }

            changed = before != (group.IsLocked, group.LockNote);
            db.SaveChanges();
            return group;
        }, CancellationToken.None);
        if (group is null)
        {
            return ApiResults.NotFound(nameof(RepoGroup));
        }

        // A repeated lock or unlock changes nothing: no log entry, event or tick (PR #16 review nit).
        if (!changed)
        {
            return Results.Ok(group);
        }

        var action = locked ? "locked" : "unlocked";
        var reason = locked && group.LockNote is { } text ? $" Note: {text}" : "";
        log.Log(LogLevel.Information, "RepoGroups", locked ? "lock" : "unlock", $"Repo Group {group.Name} {action} by {author}.{reason}",
            relatedIds: new Dictionary<string, string> { ["repoGroupId"] = group.Id.ToString() });
        events.Publish("repogroup", id);
        coordinator.Trigger();
        return Results.Ok(group);
    }

    private sealed record RepoCommandOutcome(DevCraft.Core.Workflow.WorkflowResult Result, bool Changed);

    private static IResult RepoChanged(Guid id, RepoCommandOutcome? outcome, TickCoordinator coordinator, EventHub events)
    {
        if (outcome is null)
        {
            return ApiResults.NotFound(nameof(Repo));
        }

        if (outcome.Changed)
        {
            // Refusals and confirmation requests change nothing; a failed reset still can (Features blocked, copy quarantined).
            events.Publish("repo", id);
            events.Publish("feature");
            coordinator.Trigger();
        }

        return ApiResults.From(outcome.Result);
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

    /// <summary>Summaries at a level of the configured scale, run by the Summary Agent (R5, TASK-037).</summary>
    private static void MapSituation(WebApplication app)
    {
        app.MapPost("/api/situation/summarize", async (SummarizeRequest body, ServiceEnvironment environment, TickCoordinator coordinator, EventHub events) =>
        {
            var scale = SituationSettings.NormalizeScale(environment.Config.Situation.Scale);
            if (!Enum.TryParse<SummaryType>(body.Level, ignoreCase: true, out var level) || int.TryParse(body.Level, out _)
                || !DevCraft.Core.Situation.SummaryLevels.IsValid(level, scale))
            {
                var levels = string.Join(", ", DevCraft.Core.Situation.SummaryLevels.For(scale));
                return ApiResults.Bad($"level must be one of the {scale} scale levels: {levels}.");
            }

            var agent = environment.Config.Situation.SummaryAgent;
            var choice = string.IsNullOrWhiteSpace(agent.System) || string.IsNullOrWhiteSpace(agent.Model)
                ? null
                : new BuiltInAgentChoice(agent.System, agent.Model, string.IsNullOrWhiteSpace(agent.ThinkingLevel) ? null : agent.ThinkingLevel);
            var result = await coordinator.WithEngineAsync((engine, _) => engine.StartSummary(level, scale, choice), CancellationToken.None);
            switch (result.Status)
            {
                case SummaryStartStatus.Started:
                    events.Publish("run");
                    return Results.Accepted($"/api/runs/{result.RunId}", new { runId = result.RunId, level = level.ToString(), sources = result.Sources });
                case SummaryStartStatus.Nothing:
                    return Results.Ok(new { nothing = true, level = level.ToString() });
                case SummaryStartStatus.Invalid:
                    return ApiResults.Bad(result.Error!);
                default:
                    return Results.Conflict(new { ok = false, error = result.Error });
            }
        });

        app.MapPost("/api/runs/{id:guid}/summary", async (Guid id, SummaryCallbackRequest body, IDbContextFactory<DevCraftDbContext> factory,
            DevCraft.Core.Logging.IServiceActivityLog log, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var completion = new AgentRunReporter(db, DevCraft.Core.SystemClock.Instance).CompleteSummary(id, body.Contents);
            var related = new Dictionary<string, string> { ["runId"] = id.ToString() };
            var skipped = completion.Skipped.Count == 0 ? "" : $" Skipped sources (deleted or already summarized): {string.Join(", ", completion.Skipped)}.";
            var message = completion.Ok
                ? $"Summary {completion.SummaryId} created from {completion.Linked.Count} sources.{skipped}"
                : $"Summary run {id} report rejected: {completion.Error}{skipped}";
            var level = !completion.Ok ? LogLevel.Error : completion.Skipped.Count > 0 ? LogLevel.Warning : LogLevel.Information;
            log.Log(level, "Situation", "summary", message, relatedIds: related);

            if (completion.Ok || completion.Skipped.Count > 0)
            {
                events.Publish("situation");
                events.Publish("run");
                coordinator.Trigger();
            }

            return completion.Ok
                ? Results.Ok(new { ok = true, summaryId = completion.SummaryId, linked = completion.Linked, skipped = completion.Skipped })
                : Results.Conflict(new { ok = false, error = completion.Error, skipped = completion.Skipped });
        });
    }

    private static async Task<DevCraft.Core.Git.RepoScanReport> ScanRepoGroupAsync(DevCraftDbContext db, Guid groupId, IServiceProvider services)
    {
        var log = services.GetRequiredService<DevCraft.Core.Logging.IServiceActivityLog>();
        using var scope = log.Begin("RepoGroups", "scan", $"Scanning Repo Group {groupId}", new Dictionary<string, string> { ["repoGroupId"] = groupId.ToString() });
        try
        {
            var report = await new DevCraft.Core.Git.RepoGroupScanner(db, services.GetRequiredService<DevCraft.Core.Git.ILocalGit>(), log).ScanAsync(groupId);
            scope.Complete($"Scanned {report.Path}: {report.Summary()}.", report.Notes.Count > 0 ? LogLevel.Warning : LogLevel.Information);
            var events = services.GetRequiredService<EventHub>();
            events.Publish("repo");
            events.Publish("project");
            return report;
        }
        catch (Exception exception)
        {
            scope.Fail(exception);
            throw;
        }
    }

    private static void MapCrud<T>(
        WebApplication app,
        string route,
        Func<DevCraftDbContext, DbSet<T>> set,
        Action<T, T> apply,
        Func<IQueryable<T>, IQueryable<T>> order,
        Func<DevCraftDbContext, T, IServiceProvider, Task<object>>? created = null,
        Func<T, string?>? validate = null,
        Func<IQueryable<T>, IQueryCollection, (IQueryable<T>? Query, string? Error)>? filter = null)
        where T : class
    {
        var group = app.MapGroup(route);
        group.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory, HttpRequest request) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            IQueryable<T> query = set(db).AsNoTracking();
            if (filter is not null)
            {
                var (filtered, error) = filter(query, request.Query);
                if (error is not null)
                {
                    return ApiResults.Bad(error);
                }

                query = filtered!;
            }

            return Results.Ok(await order(query).ToListAsync());
        });
        group.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var entity = await set(db).FindAsync(id);
            return entity is null ? ApiResults.NotFound(typeof(T).Name) : Results.Ok(entity);
        });
        group.MapPost("", async (T body, IDbContextFactory<DevCraftDbContext> factory, EventHub events, IServiceProvider services) =>
        {
            if (validate?.Invoke(body) is { } invalid)
            {
                return ApiResults.Bad(invalid);
            }

            await using var db = await factory.CreateDbContextAsync();
            var entity = Activator.CreateInstance<T>();
            apply(entity, body);
            set(db).Add(entity);
            await db.SaveChangesAsync();
            events.Publish(typeof(T).Name.ToLowerInvariant());
            return created is null ? Results.Ok(entity) : Results.Ok(await created(db, entity, services));
        });
        group.MapPut("/{id:guid}", async (Guid id, T body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            if (validate?.Invoke(body) is { } invalid)
            {
                return ApiResults.Bad(invalid);
            }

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
            if (!string.Equals(system.Executable, body.Executable, StringComparison.Ordinal))
            {
                // The scan resolved the old executable; runs must start the new one (beta.13 smoke, Issues).
                system.ResolvedPath = null;
            }

            system.Executable = body.Executable;
            system.Arguments = body.Arguments;
            system.InteractiveArguments = body.InteractiveArguments ?? "";
            system.ModelArg = body.ModelArg;
            system.ThinkingLevelArg = body.ThinkingLevelArg;
            system.Active = body.Active;
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true });
        });

        systems.MapPost("/{id:guid}/models", async (Guid id, AgentSystemValueRequest body, IDbContextFactory<DevCraftDbContext> factory) =>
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

        systems.MapPost("/{id:guid}/levels", async (Guid id, AgentSystemValueRequest body, IDbContextFactory<DevCraftDbContext> factory) =>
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
            agent.Role = body.Role ?? agent.Role; // a client that does not know roles keeps it (WI-145 R32)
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
        role = (agent as Agent)?.Role,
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

/// <summary>The <c>contains</c>, <c>from</c> and <c>to</c> filters of the Situation lists (R5.9, CL-018).</summary>
internal static class SituationFilters
{
    public static (IQueryable<SALogEntry>?, string?) LogEntries(IQueryable<SALogEntry> query, IQueryCollection parameters)
    {
        if (!TryRange(parameters, out var from, out var to, out var error))
        {
            return (null, error);
        }

        if (Contains(parameters) is { } text)
        {
            var lower = text.ToLowerInvariant();
            var contexts = Enum.GetValues<LogContext>().Where(c => c.ToString().Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
            query = query.Where(e => e.Contents.ToLower().Contains(lower) || contexts.Contains(e.ContextType));
        }

        if (!TryGuid(parameters, out var summaryId))
        {
            return (null, "summaryId must be a GUID.");
        }

        if (summaryId is { } parent)
        {
            query = query.Where(e => e.SummaryId == parent);
        }

        if (from is { } f)
        {
            query = query.Where(e => e.LogDate >= f);
        }

        if (to is { } t)
        {
            query = query.Where(e => e.LogDate <= t);
        }

        return (query, null);
    }

    public static (IQueryable<LogSummary>?, string?) Summaries(IQueryable<LogSummary> query, IQueryCollection parameters)
    {
        if (!TryRange(parameters, out var from, out var to, out var error))
        {
            return (null, error);
        }

        if (Contains(parameters) is { } text)
        {
            var lower = text.ToLowerInvariant();
            query = query.Where(s => s.Contents.ToLower().Contains(lower));
        }

        if (!TryGuid(parameters, out var summaryId))
        {
            return (null, "summaryId must be a GUID.");
        }

        if (summaryId is { } parent)
        {
            query = query.Where(s => s.SummaryId == parent);
        }

        // A summary matches when its covered range (or, without one, its creation date) overlaps the requested range.
        if (from is { } f)
        {
            query = query.Where(s => (s.CoveredTo ?? s.DateCreated) >= f);
        }

        if (to is { } t)
        {
            query = query.Where(s => (s.CoveredFrom ?? s.DateCreated) <= t);
        }

        return (query, null);
    }

    private static bool TryGuid(IQueryCollection parameters, out Guid? value)
    {
        value = null;
        if (!parameters.TryGetValue("summaryId", out var raw) || string.IsNullOrWhiteSpace(raw.ToString()))
        {
            return true;
        }

        if (!Guid.TryParse(raw.ToString(), out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static string? Contains(IQueryCollection parameters) =>
        parameters.TryGetValue("contains", out var value) && !string.IsNullOrWhiteSpace(value.ToString()) ? value.ToString().Trim() : null;

    private static bool TryRange(IQueryCollection parameters, out DateTime? from, out DateTime? to, out string? error)
    {
        error = null;
        to = null;
        if (!TryDate(parameters, "from", false, out from) || !TryDate(parameters, "to", true, out to))
        {
            error = "from and to must be ISO 8601 dates or times.";
            return false;
        }

        return true;
    }

    /// <summary>A date-only <c>to</c> covers that whole day.</summary>
    private static bool TryDate(IQueryCollection parameters, string key, bool endOfDay, out DateTime? value)
    {
        value = null;
        if (!parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw.ToString()))
        {
            return true;
        }

        var text = raw.ToString().Trim();
        if (!DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return false;
        }

        if (endOfDay && text.Length <= 10)
        {
            parsed = parsed.Date.AddDays(1).AddTicks(-1);
        }

        value = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        return true;
    }
}
