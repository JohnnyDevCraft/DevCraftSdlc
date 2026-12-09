using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>WI-132 TEST-201 (AC2): every entry of a 1,000,000-character, 3,000-entry history is reachable over MCP.</summary>
[Collection("Service")]
public class LargeHistoryTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LargeHistoryTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    /// <summary>TASK-201: 3,100 entries, over 1,000,000 characters, with Manager-origin and Unicode entries.</summary>
    private Guid Seed()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        _factory.WithDb(db =>
        {
            for (var i = 0; i < 3_100; i++)
            {
                db.FeatureLogs.Add(new FeatureLog
                {
                    FeatureId = featureId, Type = i % 7 == 0 ? LogType.Start : LogType.Comment, Status = FeatureStatus.Implementation,
                    Content = $"Entry {i} " + (i % 3 == 0 ? new string('ü', 320) + "😀" : new string('x', 330)),
                    Origin = i % 11 == 0 ? LogAuthor.ManagerOrigin : null, LogDate = RetrievalSeed.T0.AddSeconds(i), Iteration = 1,
                });
            }

            return db.SaveChanges();
        });
        Assert.True(_factory.WithDb(db => db.FeatureLogs.Where(l => l.FeatureId == featureId).Sum(l => l.Content!.Length)) > 1_000_000);
        return featureId;
    }

    [Fact]
    public async Task EveryLogReachableByIdOverMcp()
    {
        var featureId = Seed();
        var expected = _factory.WithDb(db => db.FeatureLogs.Where(l => l.FeatureId == featureId).Select(l => l.Id).ToHashSet());
        var agent = new McpAgent(new McpHarness(_factory));
        var seen = new List<Guid>();
        var appended = Guid.Empty;

        string? next = $"/api/features/{featureId}/logs";
        while (next is not null)
        {
            var page = await agent.OkAsync(next);
            seen.AddRange(page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()));
            if (appended == Guid.Empty)
            {
                appended = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("written while paging"))[0];
            }

            next = page["next"]?.GetValue<string>();
        }

        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.Equal(expected, seen.ToHashSet());
        Assert.DoesNotContain(appended, seen);

        foreach (var id in seen)
        {
            var text = await agent.TextAsync($"/api/features/{featureId}/logs/{id}");
            Assert.StartsWith("Entry ", text);
        }

        Assert.Equal(0, agent.Continuations);
    }
}
