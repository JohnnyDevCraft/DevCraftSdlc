using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>
/// The board, feature and work item JSON the UI relies on, captured before the response records moved to Core
/// (Beta 12 TASK-001, TEST-001, AN-05). Ids and timestamps are scrubbed; property order is kept.
/// Set <c>DEVCRAFT_RECORD_SNAPSHOTS=1</c> to write a missing fixture.
/// </summary>
[Collection("Service")]
public sealed partial class ContractSnapshotTests : IClassFixture<ServiceFactory>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly ServiceFactory _factory;

    public ContractSnapshotTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task BoardFeatureWorkItemJsonUnchanged()
    {
        var (featureId, workItemId) = Seed();
        var client = _factory.Authorized();

        var board = await client.GetStringAsync("/api/board?includeClosed=true");
        var feature = await client.GetStringAsync($"/api/features/{featureId}");
        var list = await client.GetStringAsync("/api/workitems");
        var item = await client.GetStringAsync($"/api/workitems/{workItemId}");

        AssertSnapshot("board", board);
        AssertSnapshot("feature-detail", feature);
        AssertSnapshot("workitem-list", list);
        AssertSnapshot("workitem-detail", item);

        // The Core contract types read the same JSON the UI reads.
        var boardDto = JsonSerializer.Deserialize<BoardResponse>(board, Web)!;
        Assert.Contains(boardDto.Columns.SelectMany(c => c.Cards), c => c.Id == featureId && c.Project.Name == "Snapshot Project");
        var featureDto = JsonSerializer.Deserialize<FeatureDetailResponse>(feature, Web)!;
        Assert.Equal(featureId, featureDto.Card.Id);
        Assert.Contains(featureDto.Docs, d => d.Type == FileType.Spec);
        var listDto = JsonSerializer.Deserialize<List<WorkItemSummary>>(list, Web)!;
        Assert.Contains(listDto, w => w.Id == workItemId && w.FeatureCount == 1);
        var itemDto = JsonSerializer.Deserialize<WorkItemDetail>(item, Web)!;
        Assert.Single(itemDto.Projects);
        Assert.Single(itemDto.Features);
    }

    /// <summary>TEST-120 (WI-143 R4.4, R11.2): the Repo Group details the UI and CLI read, lock fields included.</summary>
    [Fact]
    public async Task RepoGroupDetailsSnapshot()
    {
        var groupId = _factory.WithDb(db =>
        {
            var project = new Project { Name = "Snapshot Details Project", RemoteRepoUrl = "https://example.test/details" };
            var group = new RepoGroup
            {
                Name = "Snapshot Details Group", Path = "/devcraft-snapshot/no-such-group", SortOrder = 77, IsLocked = true,
                LockNote = "Release prep", LockedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            };
            db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = "details" });
            db.SaveChanges();
            return group.Id;
        });

        var details = await _factory.Authorized().GetStringAsync($"/api/repo-groups/{groupId}/details");

        // The copy's path is built with Path.Combine, so Windows reports "\\"; the contract fixture is written with "/".
        AssertSnapshot("repo-group-details", details.Replace(@"\\", "/"));
    }

    private (Guid FeatureId, Guid WorkItemId) Seed() => _factory.WithDb(db =>
    {
        var at = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var project = new Project { Name = "Snapshot Project", RemoteRepoUrl = "https://example.test/snap", Architecture = "# Arch" };
        var workItem = new WorkItem
        {
            Name = "Snapshot Item",
            Number = 900,
            ExternalId = "SNAP1",
            Status = WorkItemStatus.InProgress,
            AutomationLevel = AutomationLevel.Gated,
            System = WorkItemSystem.Trello,
            ExternalUrl = "https://trello.test/c/SNAP1",
            DateCreated = at,
        };
        workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
        var feature = new Feature
        {
            Name = "Snapshot Feature",
            Status = FeatureStatus.Implementation,
            Project = project,
            WorkItem = workItem,
            Branch = "feature/snap",
            StatusChangedAt = at,
            StartDate = at,
            Description = "Snapshot description",
        };
        feature.Docs.Add(new FeatureDoc { Type = FileType.Spec, Contents = "# Spec" });
        feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "Hello", LogDate = at });
        db.Features.Add(feature);
        db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, Feature = feature, StartedAt = at, EndedAt = at, Outcome = AgentRunOutcome.Completed, Status = FeatureStatus.Implementation });
        db.SaveChanges();
        return (feature.Id, workItem.Id);
    });

    private static void AssertSnapshot(string name, string json, [CallerFilePath] string source = "")
    {
        var normalized = Normalize(json);
        var path = Path.Combine(Path.GetDirectoryName(source)!, "Snapshots", name + ".json");
        if (!File.Exists(path) && Environment.GetEnvironmentVariable("DEVCRAFT_RECORD_SNAPSHOTS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, normalized);
        }

        Assert.True(File.Exists(path), $"Snapshot fixture {path} is missing.");
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), normalized);
    }

    /// <summary>Pretty-prints in the original property order, numbering ids by first appearance and blanking timestamps.</summary>
    private static string Normalize(string json)
    {
        var node = JsonNode.Parse(json);
        var pretty = node!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var ids = new Dictionary<string, string>();
        pretty = GuidPattern().Replace(pretty, m =>
        {
            if (!ids.TryGetValue(m.Value, out var label))
            {
                label = $"<id{ids.Count + 1}>";
                ids[m.Value] = label;
            }

            return label;
        });
        pretty = TimestampPattern().Replace(pretty, "\"<time>\"");
        return pretty.ReplaceLineEndings("\n") + "\n";
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    [GeneratedRegex("\"\\d{4}-\\d{2}-\\d{2}T[0-9:.]+Z?\"")]
    private static partial Regex TimestampPattern();
}
