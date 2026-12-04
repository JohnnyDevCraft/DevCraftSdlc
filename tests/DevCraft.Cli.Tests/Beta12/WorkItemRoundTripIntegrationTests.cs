using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TEST-029 (R3.10): a Work Item created in the CLI, edited the way the UI edits it and marked Ready from either
/// client ends in the same state, and only the service creates Features.
/// </summary>
[Collection("Service")]
public sealed partial class WorkItemRoundTripIntegrationTests : IClassFixture<RecordingLauncherServiceFactory>
{
    private readonly RecordingLauncherServiceFactory _factory;

    public WorkItemRoundTripIntegrationTests(RecordingLauncherServiceFactory factory) => _factory = factory;

    private sealed record State(WorkItemStatus Status, string? LastError, string Links, string Runs, string Features, int Launches);

    [Fact]
    public async Task CliCreateUiEditReadyGivesSameState()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var (apiProject, webProject) = _factory.WithDb(db =>
        {
            if (!db.AgentSystems.Any(s => s.Name == RecordingLauncherServiceFactory.AgentSystemName))
            {
                var system = new AgentSystem { Name = RecordingLauncherServiceFactory.AgentSystemName, Executable = "claude", Arguments = "-p", ModelArg = "--model" };
                system.Models.Add(new AgentSystemModel { Name = RecordingLauncherServiceFactory.Model, Value = RecordingLauncherServiceFactory.Model, AgentSystemId = system.Id });
                db.AgentSystems.Add(system);
            }

            var api = WorkItemData.Project("Trip Api");
            var web = WorkItemData.Project("Trip Web");
            db.Projects.AddRange(api, web);
            db.SaveChanges();
            return (api.Id, web.Id);
        });
        var ui = _factory.Authorized();

        async Task<State> Run(bool readyFromCli)
        {
            var created = await harness.Client.CreateWorkItemAsync(new WorkItemRequest("Round trip", "Desc", null, null, WorkItemSystem.AdHoc, null, null,
                AutomationLevel.Full, null, [new ProjectLinkRequest(apiProject, true)]));
            Assert.True(created.IsSuccess, created.Message);
            var id = created.Value!.Id;

            // The UI's form sends every field and the whole Project list (work-item-form.component.ts save()).
            (await ui.PutAsJsonAsync($"/api/workitems/{id}", new
            {
                name = "Round trip edited",
                system = "AdHoc",
                automationLevel = "Full",
                description = "Edited in the UI",
                repoSteps = "",
                acceptanceCriteria = "It works",
                externalId = "",
                externalUrl = "",
                projects = new[] { new { projectId = apiProject, writes = true }, new { projectId = webProject, writes = false } },
            })).EnsureSuccessStatusCode();

            if (readyFromCli)
            {
                var ready = await harness.Client.MarkWorkItemReadyAsync(id);
                Assert.True(ready.IsSuccess, ready.Message);
            }
            else
            {
                (await ui.PostAsync($"/api/workitems/{id}/ready", null)).EnsureSuccessStatusCode();
            }

            await _factory.Services.GetRequiredService<TickCoordinator>().TickAsync(false, CancellationToken.None);
            return _factory.WithDb(db =>
            {
                var item = db.WorkItems.AsNoTracking().Include(w => w.Projects).ThenInclude(p => p.Project).Single(w => w.Id == id);
                // Only this item's launches count: the earlier item's Init may start again on the same tick.
                var runIds = db.AgentRuns.AsNoTracking().Where(r => r.WorkItemId == id).Select(r => r.Id).ToHashSet();
                var runs = db.AgentRuns.AsNoTracking().Where(r => r.WorkItemId == id).Select(r => r.Kind.ToString() + (r.EndedAt == null ? ":open" : ":ended")).ToList();
                var features = db.Features.AsNoTracking().Where(f => f.WorkItemId == id).Select(f => f.Project.Name + ":" + f.Status).ToList();
                return new State(
                    item.Status,
                    item.LastError is null ? null : GuidPattern().Replace(item.LastError, "<id>"),
                    string.Join(",", item.Projects.OrderBy(p => p.Project.Name).Select(p => $"{p.Project.Name}:{p.Writes}")),
                    string.Join(",", runs.Order()),
                    string.Join(",", features.Order()),
                    _factory.Launcher.Launches.Count(l => runIds.Contains(l.RunId)));
            });
        }

        var fromUi = await Run(readyFromCli: false);
        await CloseOpenRuns();
        var fromCli = await Run(readyFromCli: true);

        Assert.Equal(fromUi, fromCli);
        Assert.NotEqual(WorkItemStatus.Unapproved, fromCli.Status);
        Assert.Equal("Trip Api:True,Trip Web:False", fromCli.Links);
    }

    [Fact]
    public void CliNeverCreatesAFeature()
    {
        var root = FindRepositoryRoot();
        var offenders = Directory.GetFiles(Path.Combine(root, "src", "DevCraft.Cli"), "*.cs", SearchOption.AllDirectories)
            .Where(file => FeatureCreateCall().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(root, file))
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>The first item's runs end before the second starts, so the second Init is not held back by the run limit.</summary>
    private Task CloseOpenRuns() => Task.Run(() => _factory.WithDb(db =>
    {
        foreach (var run in db.AgentRuns.Where(r => r.EndedAt == null))
        {
            run.EndedAt = DateTime.UtcNow;
            run.Outcome = AgentRunOutcome.Completed;
        }

        return db.SaveChanges();
    }));

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")) && !Directory.Exists(Path.Combine(directory.FullName, "src", "DevCraft.Cli")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found above the test binaries.");
    }

    /// <summary>A POST to the Feature collection, or a client method that creates one.</summary>
    [GeneratedRegex(@"(HttpMethod\.Post\s*,\s*\$?""/api/features/?""|PostAsync\w*\(\s*\$?""/api/features/?""|CreateFeatureAsync\s*\()")]
    private static partial Regex FeatureCreateCall();

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();
}
