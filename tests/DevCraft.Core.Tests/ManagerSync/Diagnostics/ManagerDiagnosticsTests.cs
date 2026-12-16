using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.Tests.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Diagnostics;

/// <summary>
/// TEST-100 to TEST-102, TEST-104 and TEST-106 (WI-151 Phase 9, R19 to R22): the cycle outcome is stored, the held list
/// pages and filters, completeness is counted per type and per Project, and no view carries a secret or content.
/// </summary>
public sealed class ManagerDiagnosticsTests
{
    private static readonly ManagerErrorRedactor Redactor = new(ManagerSyncGraph.HomeFolder, ManagerSyncGraph.DataFolder);

    [Fact]
    public async Task PartialCycleIsRecordedAndShown()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(context => context.Repos.Single(r => r.Id == tree.Repo.Id).FolderName = new string('f', 300));
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();

        await harness.RunAsync();

        var state = await harness.StateAsync();
        Assert.Equal(ManagerSyncConnectionStatus.Connected, state.ConnectionStatus);
        Assert.Equal(ManagerCycleOutcome.Partial, state.LastCycleOutcome);
        Assert.Equal(ManagerSyncDb.Start, state.LastCycleAt);
        Assert.Contains("held", state.LastCycleReason, StringComparison.Ordinal);
        var view = await StatusReader(db).ReadAsync();
        Assert.Equal(ManagerCycleOutcome.Partial, view.LastCycleOutcome);
        Assert.Equal(state.LastCycleReason, view.LastCycleReason);

        db.Write(context => context.Repos.Single(r => r.Id == tree.Repo.Id).FolderName = "shop-1");
        await harness.RunAsync();
        state = await harness.StateAsync();
        Assert.Equal(ManagerCycleOutcome.Complete, state.LastCycleOutcome);
        Assert.Null(state.LastCycleReason);

        harness.Api.OnHeartbeat = () => FakeManagerApi.Fail<ManagerSyncHeartbeatResult>(ManagerSyncErrorKind.ServerFailure, 503, "Manager failed with HTTP 503; sync will retry later.");
        await harness.RunAsync();
        state = await harness.StateAsync();
        Assert.Equal(ManagerCycleOutcome.Failed, state.LastCycleOutcome);
        Assert.Equal("Manager failed with HTTP 503; sync will retry later.", state.LastCycleReason);
    }

    [Fact]
    public async Task HeldListPagesBeyondFifty()
    {
        using var db = new ManagerSyncDb();
        ManagerSyncEntityType[] types = [ManagerSyncEntityType.Projects, ManagerSyncEntityType.Repos, ManagerSyncEntityType.Features, ManagerSyncEntityType.FeatureDocs, ManagerSyncEntityType.FeatureLogs];
        var seeded = Enumerable.Range(0, 180)
            .Select(i => new ManagerSyncRecord
            {
                EntityType = types[i % types.Length],
                SourceId = Guid.NewGuid(),
                DtoHash = "h",
                Revision = 1000 - i,
                HeldReason = "held " + i,
                HoldKind = ManagerHoldKind.Validator,
            })
            .ToList();
        db.Write(context => context.ManagerSyncRecords.AddRange(seeded));
        var query = new ManagerHeldRecordQuery(db, Redactor);

        var pages = new List<ManagerHeldPageView>();
        string? cursor = null;
        do
        {
            var page = await query.ReadAsync(new ManagerHeldFilter(Cursor: cursor));
            pages.Add(page);
            cursor = page.NextCursor;
        }
        while (cursor is not null && pages.Count < 10);

        Assert.Equal([50, 50, 50, 30], pages.Select(p => p.Items.Count));
        Assert.All(pages, p => Assert.Equal(180, p.Total));
        var all = pages.SelectMany(p => p.Items).ToList();
        Assert.Equal(180, all.Select(i => i.SourceId).Distinct().Count());
        Assert.Equal(seeded.Select(s => s.SourceId).Order(), all.Select(i => i.SourceId).Order());
        var ranks = all.Select(i => ManagerSyncEntityTypes.Rank(i.EntityType)).ToList();
        Assert.Equal(ranks.Order(), ranks);
        Assert.Equal(pages[1].Items, (await query.ReadAsync(new ManagerHeldFilter(Cursor: pages[0].NextCursor))).Items);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(new ManagerHeldFilter(Cursor: "not-a-cursor")));
    }

    [Fact]
    public async Task HeldListFiltersByNameTypeProjectReason()
    {
        using var db = new ManagerSyncDb();
        var shop = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var blog = db.AddTree("Blog", "https://github.com/o/blog.git", 2);
        await db.Scanner().ScanAsync();
        Hold(db, ManagerSyncEntityType.Repos, shop.Repo.Id, "folder name exceeds 255 characters", ManagerHoldKind.Validator);
        Hold(db, ManagerSyncEntityType.Features, blog.Feature.Id, "Waits for a repo Manager does not have.", ManagerHoldKind.Dependency, attempts: 2);
        Hold(db, ManagerSyncEntityType.FeatureDocs, blog.Doc.Id, "Manager refused this record.", ManagerHoldKind.Rejected);
        var query = new ManagerHeldRecordQuery(db, Redactor);

        async Task<List<Guid>> Ids(ManagerHeldFilter filter) => [.. (await query.ReadAsync(filter)).Items.Select(i => i.SourceId)];

        Assert.Equal([blog.Feature.Id], await Ids(new ManagerHeldFilter(EntityType: ManagerSyncEntityType.Features)));
        Assert.Equal([shop.Repo.Id], await Ids(new ManagerHeldFilter(ProjectId: shop.Project.Id)));
        Assert.Equal([blog.Doc.Id], await Ids(new ManagerHeldFilter(Reason: "REFUSED")));
        Assert.Equal([blog.Feature.Id], await Ids(new ManagerHeldFilter(Kind: ManagerHoldKind.Dependency)));
        Assert.Equal([blog.Feature.Id, blog.Doc.Id], await Ids(new ManagerHeldFilter(Text: "blog")));
        Assert.Equal([shop.Repo.Id], await Ids(new ManagerHeldFilter(Text: "shop-1")));
        Assert.Equal([blog.Doc.Id], await Ids(new ManagerHeldFilter(EntityType: ManagerSyncEntityType.FeatureDocs, Text: "Blog")));
        Assert.Empty(await Ids(new ManagerHeldFilter(EntityType: ManagerSyncEntityType.Repos, ProjectId: blog.Project.Id)));

        var feature = Assert.Single((await query.ReadAsync(new ManagerHeldFilter(EntityType: ManagerSyncEntityType.Features))).Items);
        Assert.Equal((blog.Project.Id, "Blog", "Blog feature", 2, ManagerHoldKind.Dependency), (feature.ProjectId, feature.ProjectName, feature.DisplayName, feature.HoldAttempts, feature.HoldKind));
        Assert.Null((await query.ReadAsync(new ManagerHeldFilter(Text: "blog"))).Total);
    }

    /// <summary>
    /// Code review N3: a filtered page that fills up offers a next page only when another matching record exists, so "Next
    /// page" never opens empty; when one does exist, nothing is skipped.
    /// </summary>
    [Fact]
    public async Task FilteredHeldListOffersNoEmptyNextPage()
    {
        using var db = new ManagerSyncDb();
        var records = Enumerable.Range(0, 5)
            .Select(i => new ManagerSyncRecord
            {
                EntityType = ManagerSyncEntityType.Projects,
                SourceId = Guid.NewGuid(),
                DtoHash = "h",
                Revision = 10 + i,
                HeldReason = i < 2 ? "match " + i : "other " + i,
                HoldKind = ManagerHoldKind.Validator,
            })
            .ToList();
        db.Write(context => context.ManagerSyncRecords.AddRange(records));
        var query = new ManagerHeldRecordQuery(db, Redactor);

        var full = await query.ReadAsync(new ManagerHeldFilter(Reason: "match", PageSize: 2));
        var first = await query.ReadAsync(new ManagerHeldFilter(Reason: "match", PageSize: 1));
        var second = await query.ReadAsync(new ManagerHeldFilter(Reason: "match", PageSize: 1, Cursor: first.NextCursor));

        Assert.Equal([records[0].SourceId, records[1].SourceId], full.Items.Select(i => i.SourceId));
        Assert.Null(full.NextCursor);
        Assert.Equal([records[0].SourceId], first.Items.Select(i => i.SourceId));
        Assert.NotNull(first.NextCursor);
        Assert.Equal([records[1].SourceId], second.Items.Select(i => i.SourceId));
        Assert.Null(second.NextCursor);
    }

    /// <summary>Code review N2: a cursor can be checked before the query runs, so only a bad cursor reads as one.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("1:42", true)]
    [InlineData("not-a-cursor", false)]
    [InlineData("1:-3", false)]
    [InlineData("1:2:3", false)]
    public void CursorIsCheckedBeforeTheQuery(string? cursor, bool valid) =>
        Assert.Equal(valid, ManagerHeldRecordQuery.IsValidCursor(cursor));

    [Fact]
    public async Task CompletenessCountsPerTypeAndProject()
    {
        using var db = new ManagerSyncDb();
        var engine = new ManagerSyncTestEngine(db);
        var shop = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        await engine.ScanAndPushAsync();
        var blog = db.AddTree("Blog", "https://github.com/o/blog.git", 2);
        db.AddTree("Local", "", 3);
        await engine.Scanner.ScanAsync();
        Hold(db, ManagerSyncEntityType.Repos, blog.Repo.Id, "folder name exceeds 255 characters", ManagerHoldKind.Validator);

        var view = await new ManagerCompletenessReader(db).ReadAsync();

        Assert.Equal(ManagerSyncEntityTypes.DependencyOrder, view.Types.Select(t => t.EntityType!.Value));
        Assert.Equal((1, 1, 0, 1), Counts(view.Types.Single(t => t.EntityType == ManagerSyncEntityType.Projects)));
        Assert.Equal((1, 0, 1, 1), Counts(view.Types.Single(t => t.EntityType == ManagerSyncEntityType.Repos)));
        Assert.Equal((1, 1, 0, 1), Counts(view.Types.Single(t => t.EntityType == ManagerSyncEntityType.WorkItems)));
        Assert.Equal((0, 0, 0, 0), Counts(view.Types.Single(t => t.EntityType == ManagerSyncEntityType.RepoGroups)));

        Assert.Equal(["Blog", "Local", "Shop", ManagerCompletenessReader.NoSingleProject], view.Projects.Select(p => p.Name));
        Assert.Equal((6, 0, 0, 0), Counts(view.Projects.Single(p => p.ProjectId == shop.Project.Id)));
        Assert.Equal((0, 5, 1, 0), Counts(view.Projects.Single(p => p.ProjectId == blog.Project.Id)));
        Assert.Equal((0, 0, 0, 6), Counts(view.Projects.Single(p => p.Name == "Local")));
        var none = view.Projects[^1];
        Assert.Null(none.ProjectId);
        Assert.Equal((1, 1, 0, 1), Counts(none));
    }

    [Fact]
    public async Task DiagnosticsContainNoSecretsOrContent()
    {
        const string sentinel = "SENTINEL-CONTENT-7f3a";
        const string secret = "s3cr3t-token-value";
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", $"https://user:{secret}@github.com/o/shop.git", 1);
        db.Write(context =>
        {
            context.FeatureDocs.Single(d => d.Id == tree.Doc.Id).Contents = sentinel;
            context.FeatureLogs.Single(l => l.Id == tree.Log.Id).Content = sentinel;
        });
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.OnPutBatch = call => call.Batch.EntityType == "feature_docs"
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, $"Remote https://user:{secret}@github.com/o/shop.git rejected")
            : null;
        await harness.ConnectAsync();
        await harness.RunAsync();
        Hold(db, ManagerSyncEntityType.FeatureLogs, tree.Log.Id, $"Could not reach https://user:{secret}@github.com/o/shop.git", ManagerHoldKind.Rejected);

        var status = await StatusReader(db).ReadAsync();
        var held = await new ManagerHeldRecordQuery(db, Redactor).ReadAsync(new ManagerHeldFilter());
        var completeness = await new ManagerCompletenessReader(db).ReadAsync();

        Assert.NotEmpty(held.Items);
        var text = string.Join("\n",
            System.Text.Json.JsonSerializer.Serialize(status),
            System.Text.Json.JsonSerializer.Serialize(held),
            System.Text.Json.JsonSerializer.Serialize(completeness),
            harness.Log.AllText());
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinel, text, StringComparison.Ordinal);
    }

    private static (int Acknowledged, int Pending, int Held, int Excluded) Counts(ManagerCompletenessRowView row) =>
        (row.Acknowledged, row.Pending, row.Held, row.Excluded);

    private static void Hold(ManagerSyncDb db, ManagerSyncEntityType type, Guid id, string reason, ManagerHoldKind kind, int attempts = 0) =>
        db.Write(context =>
        {
            var row = context.ManagerSyncRecords.Single(r => r.EntityType == type && r.SourceId == id);
            row.HeldReason = reason;
            row.HoldKind = kind;
            row.HoldAttempts = attempts;
        });

    private static ManagerSyncStatusReader StatusReader(ManagerSyncDb db) => new(
        db,
        new ManagerSyncSettingsStore(db, new ManagerOriginChange(new RecordingSecretStore(), db.Clock), db.Clock),
        Redactor);
}
