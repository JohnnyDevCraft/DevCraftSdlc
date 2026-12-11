using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>
/// The Work Item detail's Feature rows carry the run fields the board card has, computed by the same helper, so the row
/// menu offers the same actions as the card and the details view (WI-143 D13, TEST-063).
/// </summary>
[Collection("Service")]
public class WorkItemDetailContractTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public WorkItemDetailContractTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task FeatureRowCarriesRunFields()
    {
        var (itemId, ids) = _factory.WithDb(db =>
        {
            var project = new Project { Name = "Rows" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/rows" };
            var item = new WorkItem { Name = "Rows", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
            var waiting = new Feature { Name = "Waiting", Status = FeatureStatus.Research, Project = project, WorkItem = item };
            var requested = new Feature { Name = "Requested", Status = FeatureStatus.Research, Project = project, WorkItem = item, RunRequested = true };
            var active = new Feature { Name = "Active", Status = FeatureStatus.Research, Project = project, WorkItem = item, IsActive = true };
            // A project agent for Research, so the Run rule has an agent to wait for (AutomationLevel None waits for any).
            var system = new AgentSystem { Name = "Rows system " + project.Name, Executable = "rows" };
            var model = new AgentSystemModel { Name = "m", Value = "m", AgentSystem = system };
            db.Agents.Add(new Agent { Name = "Research rows", Status = FeatureStatus.Research, Project = project, System = system, Model = model });
            db.Features.AddRange(waiting, requested, active);
            db.SaveChanges();
            return (item.Id, new[] { waiting.Id, requested.Id, active.Id });
        });
        var client = _factory.Authorized();

        var detail = (await client.GetFromJsonAsync<JsonObject>($"/api/workitems/{itemId}"))!;
        var board = (await client.GetFromJsonAsync<JsonObject>("/api/board"))!;

        var cards = board["columns"]!.AsArray().SelectMany(c => c!["cards"]!.AsArray()).ToDictionary(c => c!["id"]!.GetValue<Guid>());
        var rows = detail["features"]!.AsArray().ToDictionary(r => r!["id"]!.GetValue<Guid>());
        foreach (var id in ids)
        {
            foreach (var field in new[] { "isActive", "runRequested", "waitingForOperator" })
            {
                Assert.Equal(cards[id]![field]!.GetValue<bool>(), rows[id]![field]!.GetValue<bool>());
            }
        }

        Assert.True(rows[ids[0]]!["waitingForOperator"]!.GetValue<bool>());
        Assert.True(rows[ids[1]]!["runRequested"]!.GetValue<bool>());
        Assert.True(rows[ids[2]]!["isActive"]!.GetValue<bool>());
        Assert.Equal("None", rows[ids[0]]!["localMergeStatus"]!.GetValue<string>());
        Assert.False(rows[ids[0]]!["localOnly"]!.GetValue<bool>());
        Assert.False(rows[ids[0]]!["canMergeLocally"]!.GetValue<bool>());
    }
}
