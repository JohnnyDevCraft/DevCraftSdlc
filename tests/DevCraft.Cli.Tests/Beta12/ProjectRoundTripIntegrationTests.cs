using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Projects;
using DevCraft.Cli.Scope;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-036: a document edited in the CLI is what the API returns, and a UI-style save shows up in the CLI (R4.8).</summary>
[Collection("Service")]
public sealed class ProjectRoundTripIntegrationTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Fact]
    public async Task CliEditVisibleViaApiAndBack()
    {
        using var harness = new CliIntegrationHarness(factory);
        var projectId = factory.WithDb(db =>
        {
            var project = new Project { Name = "RoundTrip" + Guid.NewGuid().ToString("N")[..6], Architecture = "arch v1", Discovery = "discovery v1", Theme = "theme v1", Governance = "gov v1" };
            db.Projects.Add(project);
            db.SaveChanges();
            return project.Id;
        });
        var scope = new LaunchScope(projectId, "RoundTrip");

        // CLI edit of Discovery.
        var edit = new FakeConsoleInteraction([], [ProjectsMenu.Documents, "Discovery", ProjectDocumentsScreen.Edit, ProjectDocumentsScreen.Back, ProjectsMenu.Back]);
        edit.EnqueueTextEdit("discovery from the CLI");
        new ProjectsMenu(harness.Session(edit, scope), ProjectFlowsFactory.None).Run();

        var api = (await factory.Authorized().GetFromJsonAsync<JsonObject>($"/api/projects/{projectId}"))!;
        Assert.Equal("discovery from the CLI", api["discovery"]!.GetValue<string>());
        Assert.Equal("arch v1", api["architecture"]!.GetValue<string>());
        Assert.Equal("gov v1", api["governance"]!.GetValue<string>());

        // UI-style save: the whole record with Theme changed.
        api["theme"] = "theme from the UI";
        (await factory.Authorized().PutAsJsonAsync($"/api/projects/{projectId}", api)).EnsureSuccessStatusCode();

        var view = new FakeConsoleInteraction([], [ProjectsMenu.Documents, "Theme", ProjectDocumentsScreen.View, ProjectDocumentsScreen.Back, ProjectsMenu.Back]);
        new ProjectsMenu(harness.Session(view, scope), ProjectFlowsFactory.None).Run();

        Assert.Contains("theme from the UI", view.StatusMessages);
        Assert.Contains("Discovery: 1 lines", view.StatusMessages);
    }
}
