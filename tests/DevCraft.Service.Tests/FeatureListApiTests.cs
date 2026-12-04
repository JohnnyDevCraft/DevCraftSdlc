using System.Net.Http.Json;
using System.Text.Json;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>
/// <c>GET /api/features</c> with its <c>workItemId</c> and <c>projectId</c> filters. The UI client has the method but no
/// screen calls it; the parity inventory records it as unused by the UI (Beta 12 TASK-096).
/// </summary>
[Collection("Service")]
public sealed class FeatureListApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public FeatureListApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task FiltersByWorkItemAndProject()
    {
        var (first, second) = Seed();
        var client = _factory.Authorized();

        var byWorkItem = await Ids(client, $"/api/features?workItemId={first.WorkItemId}");
        var byProject = await Ids(client, $"/api/features?projectId={second.ProjectId}");

        Assert.Equal([first.FeatureId], byWorkItem);
        Assert.Equal([second.FeatureId], byProject);
    }

    private static async Task<List<Guid>> Ids(HttpClient client, string path)
    {
        var cards = await client.GetFromJsonAsync<List<JsonElement>>(path);
        return [.. cards!.Select(c => c.GetProperty("id").GetGuid())];
    }

    private ((Guid FeatureId, Guid WorkItemId, Guid ProjectId) First, (Guid FeatureId, Guid WorkItemId, Guid ProjectId) Second) Seed() =>
        _factory.WithDb(db =>
        {
            (Feature Feature, WorkItem WorkItem, Project Project) Add(string name, int number)
            {
                var project = new Project { Name = $"{name} Project", RemoteRepoUrl = $"https://example.test/{name}" };
                var workItem = new WorkItem { Name = $"{name} Item", Number = number, System = WorkItemSystem.AdHoc };
                workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
                var feature = new Feature { Name = $"{name} Feature", Status = FeatureStatus.Discovery, Project = project, WorkItem = workItem };
                db.Features.Add(feature);
                return (feature, workItem, project);
            }

            var a = Add("ListA", 9101);
            var b = Add("ListB", 9102);
            db.SaveChanges();
            return ((a.Feature.Id, a.WorkItem.Id, a.Project.Id), (b.Feature.Id, b.WorkItem.Id, b.Project.Id));
        });
}
