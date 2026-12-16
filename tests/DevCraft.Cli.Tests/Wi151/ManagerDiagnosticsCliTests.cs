using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Cli.Tests.Wi151;

/// <summary>
/// TEST-107 and TEST-108 (WI-151 TASK-105): Settings > DevCraft Manager tells a Partial cycle from Connected and from a
/// failure, shows completeness, pages and filters the held list, and runs retry and resend after one confirmation each.
/// </summary>
public sealed class ManagerDiagnosticsCliTests
{
    private static readonly Guid ShopId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid RepoId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DocId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static ManagerStatusView Status(ManagerCycleOutcome outcome, string? reason, int excluded = 0) => new(
        ManagerSyncConnectionStatus.Connected, null, "Mac Studio", Guid.NewGuid(), "https://manage.xelseor.com", true,
        null, null, null, 0, [], 0, outcome == ManagerCycleOutcome.Failed ? reason : null, null, [], null, false, true,
        LastCycleOutcome: outcome, LastCycleAt: new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc), LastCycleReason: reason,
        ExcludedRecordCount: excluded);

    private static ManagerHeldItemView Repo => new(ManagerSyncEntityType.Repos, RepoId, "shop-1", ShopId, "Shop", "folder name exceeds 255 characters", ManagerHoldKind.Validator, 0, null);

    private static ManagerHeldItemView Doc => new(ManagerSyncEntityType.FeatureDocs, DocId, "Spec", ShopId, "Shop", "Manager refused this record.", ManagerHoldKind.Rejected, 3, null);

    private static string Json(object value) => JsonSerializer.Serialize(value, DevCraftApiClient.Json);

    private static FakeApi Paged()
    {
        var api = new FakeApi();
        api.On("GET", "/api/manager/held*", _ =>
        {
            var path = api.Requests[^1].Path;
            var page = path.Contains("cursor=c1", StringComparison.Ordinal)
                ? new ManagerHeldPageView([Doc], null, 2)
                : path.Contains("text=spec", StringComparison.Ordinal)
                    ? new ManagerHeldPageView([Doc], null, null)
                    : new ManagerHeldPageView([Repo], "c1", 2);
            return (HttpStatusCode.OK, Json(page));
        });
        api.On("POST", "/api/manager/held/retry", new ManagerActionCountResponse(true, 1));
        return api;
    }

    [Theory]
    [InlineData(ManagerCycleOutcome.Partial, "1 record is held and was not sent; see the held list.", "Last sync: Partial - 1 record is held and was not sent; see the held list.")]
    [InlineData(ManagerCycleOutcome.Complete, null, "Last sync: Complete")]
    [InlineData(ManagerCycleOutcome.Failed, "Manager failed with HTTP 503; sync will retry later.", "Last sync: Failed - Manager failed with HTTP 503; sync will retry later.")]
    public void CliShowsPartialDistinctFromConnectedAndFailure(ManagerCycleOutcome outcome, string? reason, string expected)
    {
        var lines = ManagerScreen.Lines(Status(outcome, reason, excluded: 4));

        Assert.Contains(lines, l => l.StartsWith(expected, StringComparison.Ordinal));
        Assert.Contains("Kept on this computer (local-only): 4", lines);
    }

    [Fact]
    public void CompletenessIsShownPerTypeAndProject()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/status", Status(ManagerCycleOutcome.Partial, "1 record is held and was not sent; see the held list."))
            .On("GET", "/api/manager/completeness", new ManagerCompletenessView(
                [new ManagerCompletenessRowView(ManagerSyncEntityType.Projects, null, "projects", 3, 1, 0, 2)],
                [new ManagerCompletenessRowView(null, ShopId, "Shop", 6, 0, 1, 0)]));
        var console = new FakeConsoleInteraction([], [ManagerScreen.CompletenessChoice, ManagerScreen.Back]);

        new ManagerScreen(CliSessions.Create(api, console), new RecordingBrowserLauncher(), new FakeSignInClock().Wait()).Run();

        Assert.Contains("  projects: 3 on Manager, 1 pending, 0 held, 2 kept on this computer", console.StatusMessages);
        Assert.Contains("  Shop: 6 on Manager, 0 pending, 1 held, 0 kept on this computer", console.StatusMessages);
    }

    [Fact]
    public void CliShowsPartialAndPagesHeldList()
    {
        var api = Paged();
        var console = new FakeConsoleInteraction([], [ManagerHeldScreen.NextPage, ManagerHeldScreen.FilterChoice, ManagerHeldScreen.Back]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["type"] = "", ["kind"] = "", ["reason"] = "", ["text"] = "spec" });

        new ManagerHeldScreen(CliSessions.Create(api, console)).Run();

        var gets = api.Sent("GET", "/api/manager/held").Select(r => r.Path).ToList();
        Assert.Equal(3, gets.Count);
        Assert.Contains("cursor=c1", gets[1], StringComparison.Ordinal);
        Assert.Contains("text=spec", gets[2], StringComparison.Ordinal);
        Assert.DoesNotContain("cursor=", gets[2], StringComparison.Ordinal);
        Assert.Contains(console.StatusMessages, m => m.Contains("Repos shop-1 (Shop): folder name exceeds 255 characters", StringComparison.Ordinal));
        Assert.Contains(console.StatusMessages, m => m.Contains("FeatureDocs Spec (Shop): Manager refused this record. [Rejected, 3 attempts]", StringComparison.Ordinal));
        Assert.Contains("Held records: 2 (page 2)", console.StatusMessages);
        Assert.Equal("", console.FieldEditFields.Single().Single(f => f.Key == "text").InitialValue);
        Assert.Empty(console.AskPrompts);
    }

    [Fact]
    public void CliRetryAndResendConfirmAndCallApi()
    {
        var api = Paged();
        var console = new FakeConsoleInteraction([], [
            ManagerHeldScreen.RetryOne, ManagerHeldScreen.Label(Repo), "Yes",
            ManagerHeldScreen.RetryProject, "Shop", "Yes",
            ManagerHeldScreen.RetryAll, "Yes",
            ManagerHeldScreen.Back]);

        new ManagerHeldScreen(CliSessions.Create(api, console)).Run();

        var bodies = api.Sent("POST", "/api/manager/held/retry").Select(r => JsonNode.Parse(r.Body!)!).ToList();
        Assert.Equal(3, bodies.Count);
        Assert.Equal(("Record", "Repos", RepoId.ToString()), (bodies[0]["scope"]!.GetValue<string>(), bodies[0]["entityType"]!.GetValue<string>(), bodies[0]["sourceId"]!.GetValue<string>()));
        Assert.Equal(("Project", ShopId.ToString()), (bodies[1]["scope"]!.GetValue<string>(), bodies[1]["projectId"]!.GetValue<string>()));
        Assert.Equal("All", bodies[2]["scope"]!.GetValue<string>());
        Assert.Equal(
            ["Retry Repos shop-1?", "Retry every held record of Shop?", "Retry all held records?"],
            console.SelectTitles.Where(t => t.StartsWith("Retry", StringComparison.Ordinal) && !t.StartsWith("Retry which", StringComparison.Ordinal)));

        var resendApi = new FakeApi()
            .On("GET", "/api/manager/resend-candidates", new ManagerResendCandidatesView(true, null, [new ManagerSyncRecordRefView(ManagerSyncEntityType.Repos, RepoId)]))
            .On("POST", "/api/manager/resend", new ManagerActionCountResponse(true, 1));
        var resendConsole = new FakeConsoleInteraction([], [ManagerResendScreen.MissingChoice, "Yes", ManagerResendScreen.Back]);
        new ManagerResendScreen(CliSessions.Create(resendApi, resendConsole)).Run();
        var resend = JsonNode.Parse(Assert.Single(resendApi.Sent("POST", "/api/manager/resend")).Body!)!;
        Assert.Equal(RepoId.ToString(), resend["records"]![0]!["sourceId"]!.GetValue<string>());
    }

    [Fact]
    public void DecliningSendsNothing()
    {
        var api = Paged();
        var console = new FakeConsoleInteraction([], [ManagerHeldScreen.RetryAll, "No", ManagerHeldScreen.RetryOne, ManagerHeldScreen.Label(Repo), "No", ManagerHeldScreen.Back]);

        new ManagerHeldScreen(CliSessions.Create(api, console)).Run();

        Assert.Empty(api.Sent("POST", "/api/manager/held/retry"));

        var resendApi = new FakeApi()
            .On("GET", "/api/manager/resend-candidates", new ManagerResendCandidatesView(true, null, [new ManagerSyncRecordRefView(ManagerSyncEntityType.Repos, RepoId)]));
        var resendConsole = new FakeConsoleInteraction([], [ManagerResendScreen.MissingChoice, "No", ManagerResendScreen.Back]);
        new ManagerResendScreen(CliSessions.Create(resendApi, resendConsole)).Run();
        Assert.Empty(resendApi.Sent("POST", "/api/manager/resend"));
    }
}
