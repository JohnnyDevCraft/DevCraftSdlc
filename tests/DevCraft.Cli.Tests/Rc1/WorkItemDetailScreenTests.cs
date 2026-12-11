using DevCraft.Cli.Board;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Cli.WorkItems;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>TEST-067 (WI-143 R3, R12.5): the Work Item's "Feature actions…" offers the same list as the card menu.</summary>
public sealed class WorkItemDetailScreenTests
{
    [Fact]
    public void FeatureActionsOffersSameListAsCardMenu()
    {
        var id = Guid.NewGuid();
        var featureId = Guid.NewGuid();
        var feature = new WorkItemFeature(featureId, "Login API", FeatureStatus.Blocked, "feature/x", null, "Api", "G", "/copies/api", false,
            IsActive: false, WaitingForOperator: true);
        var api = new FakeApi().On("GET", $"/api/workitems/{id}", WorkItemData.Detail(id, status: WorkItemStatus.InProgress, features: [feature]));
        var console = new FakeConsoleInteraction([], [WorkItemDetailScreen.FeatureActions, "Back", WorkItemDetailScreen.Back]);
        console.EnqueueNavigation(NavigationIntent.Open, featureId.ToString());

        new WorkItemDetailScreen(CliSessions.Create(api, console)).Show(id);

        var card = BoardTestData.Card("Login API", FeatureStatus.Blocked, waitingForOperator: true, workingCopy: "/copies/api", branch: "feature/x");
        var expected = FeatureActionEligibility.Available(card).Select(FeatureActionEligibility.Label).Append("Back").ToList();
        Assert.Equal(expected, console.SelectChoices[console.SelectTitles.IndexOf("Login API (Blocked)")]);
        Assert.Contains("Open in VS Code", expected);
    }

    /// <summary>TEST-132 (WI-143 R8.4, R9.2, A6): the path per Feature and an informational "n of m merged" roll-up.</summary>
    [Fact]
    public void ShowsLocalOnlyLabelAndMergeRollUp()
    {
        var id = Guid.NewGuid();
        var solo = new WorkItemFeature(Guid.NewGuid(), "Solo", FeatureStatus.Approval, "feature/x", null, "Solo", "G", "/copies/solo", false,
            LocalOnly: true, LocalMergeStatus: LocalMergeStatus.Merged);
        var api = new WorkItemFeature(Guid.NewGuid(), "Api", FeatureStatus.Approval, "b", "https://github.com/o/r/pull/1", "Api", "G", "/copies/api", false);
        var fake = new FakeApi().On("GET", $"/api/workitems/{id}", WorkItemData.Detail(id, status: WorkItemStatus.InProgress, features: [solo, api]));
        var console = new FakeConsoleInteraction([], [WorkItemDetailScreen.Back]);

        new WorkItemDetailScreen(CliSessions.Create(fake, console)).Show(id);

        var text = string.Join("\n", console.StatusMessages);
        Assert.Contains("Solo | Solo | Approval | G | feature/x | Local-only — no PR | Merged", text);
        Assert.Contains("Api | Api | Approval | G | b | PR https://github.com/o/r/pull/1", text);
        Assert.Contains("1 of 2 merged", text);
        Assert.DoesNotContain("all or nothing", text, StringComparison.OrdinalIgnoreCase);
    }
}
