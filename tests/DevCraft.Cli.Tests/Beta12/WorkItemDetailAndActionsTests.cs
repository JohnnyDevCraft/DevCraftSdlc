using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.WorkItems;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-027: Work Item details and the actions the UI offers (R3.7, R3.8).</summary>
public sealed class WorkItemDetailAndActionsTests
{
    private static readonly Guid Id = Guid.NewGuid();

    private static (FakeApi Api, FakeConsoleInteraction Console) Open(WorkItemDetail detail, params string[] selections)
    {
        var api = new FakeApi().On("GET", $"/api/workitems/{detail.Id}", detail);
        var console = new FakeConsoleInteraction([], [.. selections, WorkItemDetailScreen.Back]);
        return (api, console);
    }

    private static IReadOnlyList<string> Actions(FakeConsoleInteraction console) =>
        console.SelectChoices[console.SelectTitles.IndexOf(WorkItemDetailScreen.ActionsTitle)];

    [Fact]
    public void ShowsAllSections()
    {
        var featureId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var detail = WorkItemData.Detail(Id, "Fix login", WorkItemSystem.Jira, WorkItemStatus.Ready, AutomationLevel.Gated,
            lastError: "WorkInit failed: boom", lastErrorAt: WorkItemData.Created, waitingForRepoGroup: true,
            activeRunLabel: "1 Feature agent running",
            activeRuns: [new WorkItemActiveRun(Guid.NewGuid(), "StepAgent", WorkItemData.Created, featureId, "Login API")],
            waitReasons: [new WorkItemWaitReason(projectId, "Api", "Group A", "/src/a/api", "DirtyCopy", "api has uncommitted changes.")],
            projects: [WorkItemData.Link(projectId, "Api"), WorkItemData.Link(Guid.NewGuid(), "Docs", writes: false)],
            features: [new WorkItemFeature(featureId, "Login API", FeatureStatus.Implementation, "feature/login-api", "https://github.test/pr/9", "Api", "Group A", "/src/a/api", true)],
            externalId: "PROJ-1", externalUrl: "https://jira.test/PROJ-1", description: "The description", repoSteps: "The steps", acceptanceCriteria: "The criteria");
        var (api, console) = Open(detail);

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        var text = string.Join("\n", console.StatusMessages);
        foreach (var expected in new[]
                 {
                     "PROJ-1 Fix login", "Status: Ready [1 Feature agent running]", "System: Jira", "Automation: Gated", "Repo group: Group A",
                     "External URL: https://jira.test/PROJ-1", "Waiting for Repo Group", "api has uncommitted changes.", "Last error: WorkInit failed: boom",
                     "Api (Writes)", "Docs (Reference Only)", "Login API", "feature/login-api", "https://github.test/pr/9", "[Running]",
                     "StepAgent", "The description", "The steps", "The criteria",
                 })
        {
            Assert.Contains(expected, text);
        }
    }

    public static TheoryData<string, WorkItemDetail, string, bool> VisibilityCases()
    {
        var feature = new WorkItemFeature(Guid.NewGuid(), "F", FeatureStatus.Implementation, "b", null, "Api", "G", "/copy", false);
        var closed = feature with { Status = FeatureStatus.Complete, WorkingCopy = null };
        var failure = new WorkItemInitFailure(Guid.NewGuid(), false, false);
        return new()
        {
            { "Mark Ready when Unapproved", WorkItemData.Detail(Id), WorkItemDetailScreen.MarkReady, true },
            { "No Mark Ready once Ready", WorkItemData.Detail(Id, status: WorkItemStatus.Ready), WorkItemDetailScreen.MarkReady, false },
            { "Import for ADO", WorkItemData.Detail(Id, system: WorkItemSystem.ADO), WorkItemDetailScreen.ImportFromTracker, true },
            { "Import for Jira", WorkItemData.Detail(Id, system: WorkItemSystem.Jira), WorkItemDetailScreen.ImportFromTracker, true },
            { "Import for Trello", WorkItemData.Detail(Id, system: WorkItemSystem.Trello), WorkItemDetailScreen.ImportFromTracker, true },
            { "No import for AdHoc", WorkItemData.Detail(Id, system: WorkItemSystem.AdHoc), WorkItemDetailScreen.ImportFromTracker, false },
            { "No import for CustomUrl", WorkItemData.Detail(Id, system: WorkItemSystem.CustomUrl), WorkItemDetailScreen.ImportFromTracker, false },
            { "Rerun Init while waiting", WorkItemData.Detail(Id, status: WorkItemStatus.Ready, waitingForRepoGroup: true), WorkItemDetailScreen.RerunInit, true },
            { "No Rerun Init otherwise", WorkItemData.Detail(Id, status: WorkItemStatus.Ready), WorkItemDetailScreen.RerunInit, false },
            { "Interactive init after failure", WorkItemData.Detail(Id, initFailure: failure), WorkItemDetailScreen.InitInteractive, true },
            { "No interactive init while init runs", WorkItemData.Detail(Id, initFailure: failure, initRunning: true), WorkItemDetailScreen.InitInteractive, false },
            { "No interactive init without failure", WorkItemData.Detail(Id), WorkItemDetailScreen.InitInteractive, false },
            { "Dismiss shown error", WorkItemData.Detail(Id, lastError: "x", lastErrorAt: WorkItemData.Created), WorkItemDetailScreen.DismissError, true },
            { "No dismiss once dismissed", WorkItemData.Detail(Id, lastError: "x", lastErrorAt: WorkItemData.Created, lastErrorDismissed: true), WorkItemDetailScreen.DismissError, false },
            { "Feature actions for an open Feature", WorkItemData.Detail(Id, features: [feature]), WorkItemDetailScreen.FeatureActions, true },
            { "No Feature actions when none is offered", WorkItemData.Detail(Id, features: [closed]), WorkItemDetailScreen.FeatureActions, false },
            { "Cancel while open", WorkItemData.Detail(Id, status: WorkItemStatus.InProgress), WorkItemDetailScreen.Cancel, true },
            { "No cancel when complete", WorkItemData.Detail(Id, status: WorkItemStatus.Complete), WorkItemDetailScreen.Cancel, false },
            { "No cancel when canceled", WorkItemData.Detail(Id, status: WorkItemStatus.Canceled), WorkItemDetailScreen.Cancel, false },
            { "Open features when there are some", WorkItemData.Detail(Id, features: [feature]), WorkItemDetailScreen.OpenFeature, true },
            { "AI Assist always", WorkItemData.Detail(Id, status: WorkItemStatus.Complete), WorkItemDetailScreen.Assist, true },
        };
    }

    [Theory]
    [MemberData(nameof(VisibilityCases))]
    public void ActionVisibilityMatchesUi(string rule, WorkItemDetail detail, string action, bool visible)
    {
        var (api, console) = Open(detail);

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        Assert.True(Actions(console).Contains(action) == visible, rule);
    }

    [Fact]
    public void DismissErrorSendsExactErrorAt()
    {
        const string raised = "2026-12-02T10:00:00.1234560Z";
        var detail = WorkItemData.Detail(Id, lastError: "boom", lastErrorAt: DateTime.Parse(raised).ToUniversalTime());
        var api = new FakeApi()
            .On("GET", $"/api/workitems/{Id}", WorkItemData.DetailJson(detail, raised))
            .On("POST", $"/api/workitems/{Id}/dismiss-error", new { ok = true });
        var console = new FakeConsoleInteraction([], [WorkItemDetailScreen.DismissError, WorkItemDetailScreen.Back]);

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        var body = api.Sent("POST", $"/api/workitems/{Id}/dismiss-error").Single().Body!;
        Assert.Contains($"\"errorAt\":\"{raised}\"", body);
        Assert.Equal(2, api.Sent("GET", $"/api/workitems/{Id}").Count());
    }

    [Fact]
    public void MarkReadyRequiresProject()
    {
        var (api, console) = Open(WorkItemData.Detail(Id), WorkItemDetailScreen.MarkReady);
        api.On("POST", $"/api/workitems/{Id}/ready", new { ok = true });

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        Assert.Empty(api.Sent("POST", $"/api/workitems/{Id}/ready"));
        Assert.Contains(WorkItemDetailScreen.NoProjects, console.StatusMessages);

        var (linked, linkedConsole) = Open(WorkItemData.Detail(Id, projects: [WorkItemData.Link(Guid.NewGuid(), "Api")]), WorkItemDetailScreen.MarkReady);
        linked.On("POST", $"/api/workitems/{Id}/ready", new { ok = true });

        new WorkItemDetailScreen(CliSessions.Create(linked, linkedConsole)).Show(Id);

        Assert.Single(linked.Sent("POST", $"/api/workitems/{Id}/ready"));
    }

    [Fact]
    public void LinkedFeatureOpensThroughScreens()
    {
        var featureId = Guid.NewGuid();
        var feature = new WorkItemFeature(featureId, "Login API", FeatureStatus.Implementation, null, null, "Api", null, null, false);
        var (api, console) = Open(WorkItemData.Detail(Id, features: [feature]), WorkItemDetailScreen.OpenFeature);
        console.EnqueueNavigation(NavigationIntent.Open, featureId.ToString());
        var session = CliSessions.Create(api, console);
        Guid? opened = null;
        session.Screens.OpenFeature = (_, id) => opened = id;

        new WorkItemDetailScreen(session).Show(Id);

        Assert.Equal(featureId, opened);
    }

    [Fact]
    public void CancelAndReleaseUseTheUiConfirmations()
    {
        var featureId = Guid.NewGuid();
        var feature = new WorkItemFeature(featureId, "Login API", FeatureStatus.Implementation, "feature/x", null, "Api", "G", "/copies/api", false);
        var (api, console) = Open(WorkItemData.Detail(Id, status: WorkItemStatus.InProgress, features: [feature]),
            WorkItemDetailScreen.FeatureActions, "Release working copy", "Yes", WorkItemDetailScreen.Cancel, "Yes");
        console.EnqueueNavigation(NavigationIntent.Open, featureId.ToString());
        api.On("POST", $"/api/features/{featureId}/release-copy", new { ok = true })
            .On("POST", $"/api/workitems/{Id}/cancel", new { ok = true });

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        Assert.Contains(console.SelectTitles, t => t.StartsWith("Release the working copy /copies/api from \"Login API\"? No git command runs"));
        Assert.Contains(WorkItemDetailScreen.CancelConfirmation, console.SelectTitles);
        Assert.Single(api.Sent("POST", $"/api/features/{featureId}/release-copy"));
        Assert.Single(api.Sent("POST", $"/api/workitems/{Id}/cancel"));
    }

    [Fact]
    public void ReleaseRefusedWithEmptyBranchOffersNoMakeSafe()
    {
        var featureId = Guid.NewGuid();
        var feature = new WorkItemFeature(featureId, "Login API", FeatureStatus.Implementation, "", null, "Api", "G", "/copies/api", false);
        var (api, console) = Open(WorkItemData.Detail(Id, status: WorkItemStatus.InProgress, features: [feature]),
            WorkItemDetailScreen.FeatureActions, "Release working copy", "Yes");
        console.EnqueueNavigation(NavigationIntent.Open, featureId.ToString());
        api.On("POST", $"/api/features/{featureId}/release-copy", new { ok = false, error = "The copy has uncommitted changes." }, HttpStatusCode.Conflict);

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        Assert.DoesNotContain(console.SelectTitles, t => t.Contains("Make safe and release", StringComparison.Ordinal));
        Assert.Empty(api.Sent("POST", $"/api/features/{featureId}/make-safe-release"));
        Assert.Contains(console.StatusMessages, m => m.Contains("The copy has uncommitted changes.", StringComparison.Ordinal));
    }

    [Fact]
    public void ImportFromTrackerPrefillsReference()
    {
        var (api, console) = Open(WorkItemData.Detail(Id, system: WorkItemSystem.Jira, externalUrl: "https://jira.test/PROJ-1"), WorkItemDetailScreen.ImportFromTracker);
        api.On("POST", $"/api/workitems/{Id}/import", new { ok = true });

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        Assert.Equal("https://jira.test/PROJ-1", console.FieldEditFields.Single().Single().InitialValue);
        Assert.Contains("Paste the Jira item's URL or ID.", console.FieldEditTitles.Single());
        Assert.Equal("https://jira.test/PROJ-1", JsonNode.Parse(api.Sent("POST", $"/api/workitems/{Id}/import").Single().Body!)!["reference"]!.GetValue<string>());
        Assert.Contains(WorkItemDetailScreen.ImportStarted, console.StatusMessages);
        Assert.Empty(console.AskPrompts);
    }

    [Fact]
    public void NotFoundReturns()
    {
        var api = new FakeApi().On("GET", $"/api/workitems/{Id}", new { error = "Work Item not found." }, HttpStatusCode.NotFound);
        var console = new FakeConsoleInteraction([]);

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(Id);

        Assert.Contains("Work Item not found.", console.StatusMessages);
        Assert.Empty(console.SelectTitles);
    }
}
