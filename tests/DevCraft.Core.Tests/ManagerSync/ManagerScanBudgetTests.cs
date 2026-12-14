using System.Diagnostics;
using DevCraft.Core.Domain;
using Xunit.Abstractions;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-093: a scan of a SQLite database shaped like the operator's (Research T6: 34 projects, 129 work items, 127
/// features, 694 documents of about 10 MB, 156 logs; about 1,300 records) stays within 500 ms. It runs alone, outside
/// the parallel test classes, so the time measured is the scan's and not the machine's load. A warm-up scan of a small
/// tree runs first: the service scans every interval, so the budget is for code that is already compiled, and on a slow
/// CI runner first-call JIT alone could otherwise take most of it. Shared CI runners are noisy (one ubuntu run took 673 ms
/// for a scan that takes about 200 ms locally, PR #8 review 3, nit N5), so on CI the budget is
/// <see cref="CiBudgetMilliseconds"/>: it still catches a scan that grows by an order of magnitude without failing at random.
/// </summary>
[Collection(ManagerScanBudgetCollection.Name)]
public class ManagerScanBudgetTests(ITestOutputHelper output)
{
    private const int LocalBudgetMilliseconds = 500;
    private const int CiBudgetMilliseconds = 2_000;
    private const int TargetDocumentBytes = 10 * 1024 * 1024;

    private static readonly int BudgetMilliseconds =
        string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")) ? LocalBudgetMilliseconds : CiBudgetMilliseconds;

    [Fact]
    public async Task ScanOfTenMegabyteFixtureIsWithinBudget()
    {
        await WarmUpAsync();
        using var db = new ManagerSyncDb();
        var records = Seed(db);
        var scanner = db.Scanner();

        var first = Stopwatch.StartNew();
        var initial = await scanner.ScanAsync();
        first.Stop();

        var steady = Stopwatch.StartNew();
        var unchanged = await scanner.ScanAsync();
        steady.Stop();

        // A document of a Project with a remote: local-only Projects are excluded and not tracked (WI-151 R16).
        db.Write(context => context.FeatureDocs.Where(d => context.Features.Any(f => f.Id == d.FeatureId && f.Project.RemoteRepoUrl != ""))
            .OrderBy(d => d.Id).First().Contents += " edited");
        var oneChange = Stopwatch.StartNew();
        var changed = await scanner.ScanAsync();
        oneChange.Stop();

        output.WriteLine($"budget {BudgetMilliseconds} ms; records {records}; first scan {first.ElapsedMilliseconds} ms; unchanged scan {steady.ElapsedMilliseconds} ms; one change {oneChange.ElapsedMilliseconds} ms");
        Assert.True(initial.Excluded > 0);
        Assert.Equal(records, initial.Created + initial.Excluded);
        Assert.Equal(records, unchanged.Unchanged + unchanged.Excluded);
        Assert.Equal(1, changed.Changed);
        Assert.True(first.ElapsedMilliseconds < BudgetMilliseconds, $"First scan took {first.ElapsedMilliseconds} ms.");
        Assert.True(steady.ElapsedMilliseconds < BudgetMilliseconds, $"Unchanged scan took {steady.ElapsedMilliseconds} ms.");
        Assert.True(oneChange.ElapsedMilliseconds < BudgetMilliseconds, $"Scan with one change took {oneChange.ElapsedMilliseconds} ms.");
    }

    /// <summary>
    /// TEST-103 (WI-151 TASK-102): with 5,000 held logs, the first held page and a text search that reads every held record
    /// chunk by chunk both stay within the scan budget.
    /// </summary>
    [Fact]
    public async Task HeldQueryStaysWithinScanBudget()
    {
        await WarmUpAsync();
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var logs = Enumerable.Range(0, 5_000)
            .Select(i => new FeatureLog { FeatureId = tree.Feature.Id, Type = LogType.Comment, Status = FeatureStatus.Discovery, Content = $"log {i}", LogDate = ManagerSyncDb.Start.AddMinutes(i) })
            .ToList();
        db.Write(context => context.FeatureLogs.AddRange(logs));
        await db.Scanner().ScanAsync();
        db.Write(context =>
        {
            foreach (var row in context.ManagerSyncRecords.Where(r => r.EntityType == Core.Domain.ManagerSync.ManagerSyncEntityType.FeatureLogs))
            {
                row.HeldReason = "Manager refused this record.";
                row.HoldKind = Core.Domain.ManagerSync.ManagerHoldKind.Rejected;
            }
        });
        var query = new Core.ManagerSync.ManagerHeldRecordQuery(db, new Core.ManagerSync.ManagerErrorRedactor(ManagerSyncGraph.HomeFolder, ManagerSyncGraph.DataFolder));
        await query.ReadAsync(new Core.ManagerSync.ManagerHeldFilter(PageSize: 5));

        var first = Stopwatch.StartNew();
        var page = await query.ReadAsync(new Core.ManagerSync.ManagerHeldFilter());
        first.Stop();
        var search = Stopwatch.StartNew();
        var found = await query.ReadAsync(new Core.ManagerSync.ManagerHeldFilter(Text: "no such name"));
        search.Stop();

        output.WriteLine($"budget {BudgetMilliseconds} ms; first page {first.ElapsedMilliseconds} ms; full search {search.ElapsedMilliseconds} ms");
        Assert.Equal(50, page.Items.Count);
        Assert.Equal(5_001, page.Total);
        Assert.Empty(found.Items);
        Assert.True(first.ElapsedMilliseconds < BudgetMilliseconds, $"First held page took {first.ElapsedMilliseconds} ms.");
        Assert.True(search.ElapsedMilliseconds < BudgetMilliseconds, $"Held search took {search.ElapsedMilliseconds} ms.");
    }

    /// <summary>Scans, then rescans with one change, a one-project tree, so every scan and redaction path is compiled.</summary>
    private static async Task WarmUpAsync()
    {
        using var warm = new ManagerSyncDb();
        warm.AddTree("Warm", "https://github.com/o/warm.git", 1);
        var scanner = warm.Scanner();
        await scanner.ScanAsync();
        warm.Write(context => context.FeatureDocs.OrderBy(d => d.Id).First().Contents += " edited");
        await scanner.ScanAsync();
    }

    /// <summary>Seeds the fixture in one write and returns the number of synced records.</summary>
    private static int Seed(ManagerSyncDb db)
    {
        var random = new Random(128);
        var group = new RepoGroup { Name = "Copies", Path = "/tmp/copies", ForPrs = true };
        var projects = Enumerable.Range(1, 34).Select(i => new Project
        {
            Name = $"Project {i}",
            RemoteRepoUrl = i % 2 == 0 ? $"https://github.com/o/p{i}.git" : "",
            Architecture = Text(random, 2_000),
            Discovery = Text(random, 1_000),
        }).ToList();
        var repos = projects.Select((p, i) => new Repo { ProjectId = p.Id, FolderName = $"p{i}-1", RepoGroupId = group.Id }).ToList();
        var items = Enumerable.Range(1, 129).Select(i => new WorkItem
        {
            Number = i,
            Name = $"Work {i}",
            Description = Text(random, 500),
            Dossier = Text(random, 4_000),
            DateCreated = ManagerSyncDb.Start,
        }).ToList();
        var links = items.Select((w, i) => new WorkItemProject { WorkItemId = w.Id, ProjectId = projects[i % projects.Count].Id, Writes = true }).ToList();
        links.Add(new WorkItemProject { WorkItemId = items[0].Id, ProjectId = projects[1].Id });
        var features = Enumerable.Range(0, 127).Select(i => new Feature
        {
            Name = $"Feature {i}",
            ProjectId = links[i].ProjectId,
            WorkItemId = links[i].WorkItemId,
            RepoId = repos[i % repos.Count].Id,
            StartDate = ManagerSyncDb.Start,
            StatusChangedAt = ManagerSyncDb.Start,
        }).ToList();
        var docBytes = TargetDocumentBytes / 694;
        var docs = Enumerable.Range(0, 694).Select(i => new FeatureDoc
        {
            FeatureId = features[i % features.Count].Id,
            Type = (FileType)(i % 9),
            Contents = Text(random, docBytes),
        }).ToList();
        var logs = Enumerable.Range(0, 156).Select(i => new FeatureLog
        {
            FeatureId = features[i % features.Count].Id,
            Type = LogType.Comment,
            Content = Text(random, 300),
            LogDate = ManagerSyncDb.Start,
        }).ToList();

        db.Write(context =>
        {
            context.RepoGroups.Add(group);
            context.Projects.AddRange(projects);
            context.Repos.AddRange(repos);
            context.WorkItems.AddRange(items);
            context.WorkItemProjects.AddRange(links);
            context.Features.AddRange(features);
            context.FeatureDocs.AddRange(docs);
            context.FeatureLogs.AddRange(logs);
        });
        return 1 + projects.Count + repos.Count + items.Count + links.Count + features.Count + docs.Count + logs.Count;
    }

    private static string Text(Random random, int length)
    {
        const string Alphabet = "abcdefghijklmnopqrstuvwxyz      \n#*-";
        return string.Create(length, random, (span, r) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = Alphabet[r.Next(Alphabet.Length)];
            }
        });
    }
}
