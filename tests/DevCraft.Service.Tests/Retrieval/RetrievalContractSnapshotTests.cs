using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>
/// WI-132 R6.4, TASK-109: the manifest, log index and resource chunk JSON match the typed Core contracts and a recorded
/// snapshot. IDs, timestamps, revisions and cursors are scrubbed; property order is kept. Set
/// <c>DEVCRAFT_RECORD_SNAPSHOTS=1</c> to write a missing fixture.
/// </summary>
[Collection("Service")]
public sealed partial class RetrievalContractSnapshotTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Fact]
    public async Task ManifestLogIndexAndChunkJsonMatchContracts()
    {
        var featureId = factory.WithDb(db =>
        {
            var project = new Project { Name = "Snapshot project", RemoteRepoUrl = "https://example.test/snap", Architecture = "# Arch" };
            var workItem = new WorkItem { Name = "Snapshot item", Number = 4242, Status = WorkItemStatus.InProgress, Description = "Short description", Dossier = "# Dossier" };
            var feature = new Feature { Name = "Snapshot feature", Description = "Feature text", Status = FeatureStatus.Implementation, Project = project, WorkItem = workItem, Iteration = 2 };
            feature.Docs.Add(new FeatureDoc { Type = FileType.Spec, Contents = "# Spec" });
            feature.Logs.Add(new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Approval, Content = "Fix the null check.", Iteration = 2, LogDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
            db.Features.Add(feature);
            db.SaveChanges();
            return feature.Id;
        });
        var client = factory.Authorized();

        var manifest = await client.GetStringAsync($"/api/features/{featureId}/context");
        var index = await client.GetStringAsync($"/api/features/{featureId}/logs");
        var logUrl = JsonNode.Parse(index)!["items"]![0]!["url"]!.GetValue<string>();
        var chunk = await client.GetStringAsync(logUrl);

        AssertRoundTrips<FeatureManifest>(manifest);
        AssertRoundTrips<LogIndexPage>(index);
        AssertRoundTrips<ResourceChunk>(chunk);
        AssertSnapshot("manifest", manifest);
        AssertSnapshot("log-index", index);
        AssertSnapshot("resource-chunk", chunk);
    }

    /// <summary>The typed contract reads every property the service wrote and writes them back the same.</summary>
    private static void AssertRoundTrips<T>(string json)
    {
        var typed = JsonSerializer.Deserialize<T>(json, DevCraftApiClient.Json)!;
        var again = JsonSerializer.Serialize(typed, DevCraft.Core.Retrieval.RetrievalJson.Options);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(again)), $"{typeof(T).Name} does not round-trip:\n{json}\n{again}");
    }

    private static void AssertSnapshot(string name, string json, [CallerFilePath] string source = "")
    {
        var normalized = Normalize(json);
        var path = Path.Combine(Path.GetDirectoryName(source)!, "..", "Snapshots", name + ".json");
        if (!File.Exists(path) && Environment.GetEnvironmentVariable("DEVCRAFT_RECORD_SNAPSHOTS") == "1")
        {
            File.WriteAllText(path, normalized);
        }

        Assert.True(File.Exists(path), $"Snapshot fixture {path} is missing.");
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), normalized);
    }

    private static string Normalize(string json)
    {
        var pretty = JsonNode.Parse(json)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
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
        pretty = RevisionPattern().Replace(pretty, m => m.Groups[1].Value + "<rev>");
        pretty = CursorPattern().Replace(pretty, "cursor=<cursor>");
        return pretty.ReplaceLineEndings("\n") + "\n";
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    [GeneratedRegex("\"\\d{4}-\\d{2}-\\d{2}T[0-9:.]+Z?\"")]
    private static partial Regex TimestampPattern();

    [GeneratedRegex("((?:\"revision\": \"|revision=))[0-9a-f]{16}")]
    private static partial Regex RevisionPattern();

    [GeneratedRegex("cursor=[A-Za-z0-9_-]+")]
    private static partial Regex CursorPattern();
}
