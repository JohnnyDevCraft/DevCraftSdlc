using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Cli.Scope;
using DevCraft.Cli.WorkItems;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-025: the Work Item create and edit form (R3.4, R3.5, R3.6, AN-02, TASK-106).</summary>
[Collection("Service")]
public sealed class WorkItemFormTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public WorkItemFormTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public void AllFieldsRoundTrip()
    {
        var id = Guid.NewGuid();
        var created = WorkItemData.Summary("Fix login", id: id);
        var detail = WorkItemData.Detail(id, "Fix login", WorkItemSystem.Jira, automation: AutomationLevel.Gated, externalId: "PROJ-1",
            externalUrl: "https://jira.test/PROJ-1", description: "Desc", repoSteps: "Steps", acceptanceCriteria: "Done when");
        var api = new FakeApi()
            .On("GET", "/api/projects", Array.Empty<Project>())
            .On("POST", "/api/workitems", created, HttpStatusCode.Created)
            .On("GET", $"/api/workitems/{id}", detail)
            .On("PUT", $"/api/workitems/{id}", created);
        var console = new FakeConsoleInteraction([],
        [
            nameof(WorkItemSystem.Jira), nameof(AutomationLevel.Gated),
            WorkItemEditor.EditDescription, WorkItemEditor.EditRepoSteps, WorkItemEditor.EditAcceptanceCriteria, WorkItemEditor.Save,
        ]);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            [WorkItemEditor.NameKey] = "Fix login",
            [WorkItemEditor.ExternalIdKey] = "PROJ-1",
            [WorkItemEditor.ExternalUrlKey] = "https://jira.test/PROJ-1",
        });
        console.EnqueueTextEdit("Desc");
        console.EnqueueTextEdit("Steps");
        console.EnqueueTextEdit("Done when");
        var session = CliSessions.Create(api, console);

        Assert.Equal(id, new WorkItemEditor(session).Create());

        var body = JsonNode.Parse(api.Sent("POST", "/api/workitems").Single().Body!)!;
        Assert.Equal("Fix login", body["name"]!.GetValue<string>());
        Assert.Equal("Jira", body["system"]!.GetValue<string>());
        Assert.Equal("Gated", body["automationLevel"]!.GetValue<string>());
        Assert.Equal("PROJ-1", body["externalId"]!.GetValue<string>());
        Assert.Equal("https://jira.test/PROJ-1", body["externalUrl"]!.GetValue<string>());
        Assert.Equal("Desc", body["description"]!.GetValue<string>());
        Assert.Equal("Steps", body["repoSteps"]!.GetValue<string>());
        Assert.Equal("Done when", body["acceptanceCriteria"]!.GetValue<string>());

        // Edit opens pre-filled with what the service holds, and the current choices come first.
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            [WorkItemEditor.NameKey] = "Fix login again",
            [WorkItemEditor.ExternalIdKey] = "PROJ-1",
            [WorkItemEditor.ExternalUrlKey] = "https://jira.test/PROJ-1",
        });
        int selectsBefore = console.SelectChoices.Count;

        Assert.True(new WorkItemEditor(session).Edit(id));

        var fields = console.FieldEditFields[^1];
        Assert.Equal("Fix login", fields.Single(f => f.Key == WorkItemEditor.NameKey).InitialValue);
        Assert.Equal("PROJ-1", fields.Single(f => f.Key == WorkItemEditor.ExternalIdKey).InitialValue);
        Assert.Equal("https://jira.test/PROJ-1", fields.Single(f => f.Key == WorkItemEditor.ExternalUrlKey).InitialValue);
        Assert.Equal("Jira", console.SelectChoices[selectsBefore][0]);
        Assert.Equal("Gated", console.SelectChoices[selectsBefore + 1][0]);
        var put = JsonNode.Parse(api.Sent("PUT", $"/api/workitems/{id}").Single().Body!)!.AsObject();
        Assert.Equal("Fix login again", put["name"]!.GetValue<string>());
        Assert.Equal("Desc", put["description"]!.GetValue<string>());
        Assert.Equal("Steps", put["repoSteps"]!.GetValue<string>());
        Assert.Equal("Done when", put["acceptanceCriteria"]!.GetValue<string>());
        Assert.False(put.ContainsKey("projects"));
        Assert.Empty(console.AskPrompts);
    }

    [Fact]
    public void CreateReadsProjectsBeforeTheFormSoAFailedReadLosesNoInput()
    {
        var api = new FakeApi().On("GET", "/api/projects", new { error = "Database unavailable." }, HttpStatusCode.InternalServerError);
        var console = new FakeConsoleInteraction([]);

        var created = new WorkItemEditor(CliSessions.Create(api, console)).Create();

        Assert.Null(created);
        Assert.Empty(console.FieldEditFields);
        Assert.Contains(console.StatusMessages, m => m.Contains("Database unavailable.", StringComparison.Ordinal));
    }

    [Fact]
    public void ScopedCreatePreselectsProject()
    {
        var scoped = WorkItemData.Project("Api");
        var other = WorkItemData.Project("Web");
        var third = WorkItemData.Project("Docs");
        var created = WorkItemData.Summary("Scoped");
        var api = new FakeApi()
            .On("GET", "/api/projects", new[] { scoped, other, third })
            .On("POST", "/api/workitems", created, HttpStatusCode.Created);
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [WorkItemEditor.NameKey] = "Scoped" });
        console.EnqueueSelectMany("Web");

        new WorkItemEditor(CliSessions.Create(api, console, new LaunchScope(scoped.Id, "Api"))).Create();

        Assert.Equal(WorkItemEditor.MoreProjectsTitle("Api"), console.SelectManyTitles.Single());
        Assert.DoesNotContain("Api", console.SelectManyChoices.Single());
        var projects = JsonNode.Parse(api.Sent("POST", "/api/workitems").Single().Body!)!["projects"]!.AsArray();
        Assert.Equal(new[] { scoped.Id, other.Id }, projects.Select(p => p!["projectId"]!.GetValue<Guid>()).ToArray());
        Assert.All(projects, p => Assert.True(p!["writes"]!.GetValue<bool>()));
    }

    [Fact]
    public void EditOmitsProjectsSoNoLinkIsReplaced()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var (itemId, apiId, webId) = _factory.WithDb(db =>
        {
            var apiProject = WorkItemData.Project("Form Api " + Guid.NewGuid().ToString("N")[..6]);
            var webProject = WorkItemData.Project("Form Web " + Guid.NewGuid().ToString("N")[..6]);
            var item = new WorkItem { Name = "Two links", Number = Random.Shared.Next(100_000, 900_000) };
            item.Projects.Add(new WorkItemProject { Project = apiProject, Writes = true });
            item.Projects.Add(new WorkItemProject { Project = webProject, Writes = false });
            db.WorkItems.Add(item);
            db.SaveChanges();
            return (item.Id, apiProject.Id, webProject.Id);
        });
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [WorkItemEditor.NameKey] = "Renamed in scope" });

        Assert.True(new WorkItemEditor(harness.Session(console, new LaunchScope(apiId, "Form Api"))).Edit(itemId));

        var (name, links) = _factory.WithDb(db =>
        {
            var item = db.WorkItems.AsNoTracking().Include(w => w.Projects).Single(w => w.Id == itemId);
            return (item.Name, item.Projects.Select(p => (p.ProjectId, p.Writes)).OrderBy(p => p.Writes).ToList());
        });
        Assert.Equal("Renamed in scope", name);
        Assert.Equal(new[] { (webId, false), (apiId, true) }, links);
        Assert.Empty(console.AskPrompts);
    }
}
