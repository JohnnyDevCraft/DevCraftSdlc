using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// Feature log entries that came from DevCraft Manager read "Manager (remote)" with their origin, in the log view and in
/// the agent context, so people and agents can tell them from local input (WI-128 TEST-137, TASK-124; R33, D9).
/// </summary>
[Collection("Service")]
public sealed class RemoteLogDisplayTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public RemoteLogDisplayTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private Guid Seed() => _factory.WithDb(db =>
    {
        var project = new Project { Name = "Remote" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/remote" };
        var item = new WorkItem { Name = "Remote item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
        var feature = new Feature { Name = "Remote log feature", Status = FeatureStatus.Implementation, Project = project, WorkItem = item };
        var at = DateTime.UtcNow.AddMinutes(-5);
        feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "typed here", LogDate = at });
        feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "queued on Manager", LogDate = at.AddMinutes(1), Origin = LogAuthor.ManagerOrigin });
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    private static void AssertAuthors(JsonNode logs, string remoteContent = "queued on Manager")
    {
        var local = logs.AsArray().Single(l => l!["content"]!.GetValue<string>() == "typed here")!;
        var remote = logs.AsArray().Single(l => l!["content"]!.GetValue<string>() == remoteContent)!;
        Assert.Equal(("Operator", null), (local["author"]!.GetValue<string>(), local["origin"]?.GetValue<string>()));
        Assert.Equal(("Manager (remote)", "Manager"), (remote["author"]!.GetValue<string>(), remote["origin"]?.GetValue<string>()));
    }

    [Fact]
    public async Task LogViewShowsManagerRemote()
    {
        var id = Seed();

        var detail = JsonNode.Parse(await _factory.Authorized().GetStringAsync($"/api/features/{id}"))!;

        // Security review 2, finding 3: agents also read this endpoint, so remote text is wrapped here too; UI and CLI unwrap it.
        AssertAuthors(detail["logs"]!, RemoteInstructionText.Wrap("queued on Manager"));
    }

    [Fact]
    public async Task AgentContextShowsManagerRemote()
    {
        var id = Seed();

        var client = _factory.Authorized();

        // WI-132: agents read the log through the index and single entries. Security review finding 1: remote text stays
        // inside an untrusted-input delimiter there; local text is unchanged.
        var index = JsonNode.Parse(await client.GetStringAsync($"/api/features/{id}/logs"))!["items"]!.AsArray();
        var logs = new JsonArray();
        foreach (var item in index)
        {
            var entry = JsonNode.Parse(await client.GetStringAsync(item!["url"]!.GetValue<string>()))!;
            logs.Add(new JsonObject
            {
                ["content"] = entry["text"]!.GetValue<string>(),
                ["author"] = entry["metadata"]!["author"]!.GetValue<string>(),
                ["origin"] = entry["origin"]?.GetValue<string>(),
            });
        }

        AssertAuthors(logs, RemoteInstructionText.Wrap("queued on Manager"));
        Assert.StartsWith(RemoteInstructionText.Opening, RemoteInstructionText.Wrap("queued on Manager"));
    }
}
