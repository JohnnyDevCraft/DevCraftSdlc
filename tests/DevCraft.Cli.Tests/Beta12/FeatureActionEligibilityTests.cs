using DevCraft.Cli.Board;
using DevCraft.Core.Api;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TEST-016: the card actions mirror <c>availableActions</c> in the UI's feature-actions.service.ts, one case per
/// action and status combination.
/// </summary>
public sealed class FeatureActionEligibilityTests
{
    public static TheoryData<FeatureStatus> AllStatuses()
    {
        TheoryData<FeatureStatus> data = [];
        foreach (FeatureStatus status in Enum.GetValues<FeatureStatus>())
        {
            data.Add(status);
        }

        return data;
    }

    private static bool Open(FeatureStatus status) => status is not (FeatureStatus.Complete or FeatureStatus.Canceled);

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void RunOnlyWhenWaitingForOperatorIdleAndOpen(FeatureStatus status)
    {
        Assert.Equal(Open(status), Has(BoardTestData.Card(status: status, waitingForOperator: true), FeatureAction.Run));
        Assert.False(Has(BoardTestData.Card(status: status, waitingForOperator: true, isActive: true), FeatureAction.Run));
        Assert.False(Has(BoardTestData.Card(status: status, waitingForOperator: false), FeatureAction.Run));
    }

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void UnblockOnlyWhenBlocked(FeatureStatus status) =>
        Assert.Equal(status == FeatureStatus.Blocked, Has(BoardTestData.Card(status: status), FeatureAction.Unblock));

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void CompleteAndReturnOnlyInApproval(FeatureStatus status)
    {
        Assert.Equal(status == FeatureStatus.Approval, Has(BoardTestData.Card(status: status), FeatureAction.Complete));
        Assert.Equal(status == FeatureStatus.Approval, Has(BoardTestData.Card(status: status), FeatureAction.Return));
    }

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void MovesOnlyInImplementation(FeatureStatus status)
    {
        Assert.Equal(status == FeatureStatus.Implementation, Has(BoardTestData.Card(status: status), FeatureAction.MoveToApproval));
        Assert.Equal(status == FeatureStatus.Implementation, Has(BoardTestData.Card(status: status), FeatureAction.MoveToComplete));
    }

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void CancelWhenOpenEvenWhileActive(FeatureStatus status)
    {
        Assert.Equal(Open(status), Has(BoardTestData.Card(status: status), FeatureAction.Cancel));
        Assert.Equal(Open(status), Has(BoardTestData.Card(status: status, isActive: true), FeatureAction.Cancel));
    }

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void ReleaseWhenCopyAndIdleIncludingClosed(FeatureStatus status)
    {
        Assert.True(Has(BoardTestData.Card(status: status, workingCopy: "/copies/a"), FeatureAction.Release));
        Assert.False(Has(BoardTestData.Card(status: status, workingCopy: "/copies/a", isActive: true), FeatureAction.Release));
        Assert.False(Has(BoardTestData.Card(status: status, workingCopy: null), FeatureAction.Release));
    }

    [Fact]
    public void OrderMatchesTheUi()
    {
        var card = BoardTestData.Card(status: FeatureStatus.Implementation, waitingForOperator: true, workingCopy: "/c");

        Assert.Equal(
            [FeatureAction.Run, FeatureAction.MoveToApproval, FeatureAction.MoveToComplete, FeatureAction.Cancel, FeatureAction.Release, FeatureAction.OpenInVsCode, FeatureAction.OpenInTerminal],
            FeatureActionEligibility.Available(card));
    }

    [Fact]
    public void LabelsMatchTheUi()
    {
        Assert.Equal("Run", FeatureActionEligibility.Label(FeatureAction.Run));
        Assert.Equal("Unblock", FeatureActionEligibility.Label(FeatureAction.Unblock));
        Assert.Equal("Complete", FeatureActionEligibility.Label(FeatureAction.Complete));
        Assert.Equal("Return to Implementation", FeatureActionEligibility.Label(FeatureAction.Return));
        Assert.Equal("Move to Approval", FeatureActionEligibility.Label(FeatureAction.MoveToApproval));
        Assert.Equal("Move to Complete", FeatureActionEligibility.Label(FeatureAction.MoveToComplete));
        Assert.Equal("Cancel", FeatureActionEligibility.Label(FeatureAction.Cancel));
        Assert.Equal("Release working copy", FeatureActionEligibility.Label(FeatureAction.Release));
    }

    [Theory]
    [InlineData(ApiResultKind.Refused, 409, "feature/x", true)]
    [InlineData(ApiResultKind.Refused, 409, null, false)]
    [InlineData(ApiResultKind.Refused, 409, "  ", false)]
    [InlineData(ApiResultKind.Refused, 500, "feature/x", false)]
    [InlineData(ApiResultKind.Ok, 200, "feature/x", false)]
    [InlineData(ApiResultKind.NotFound, 409, "feature/x", false)]
    [InlineData(ApiResultKind.Unreachable, null, "feature/x", false)]
    public void MakeSafeOnlyAfterRelease409ErrorWithBranch(ApiResultKind kind, int? status, string? branch, bool offered)
    {
        var result = new ApiResult(kind, kind == ApiResultKind.Ok ? null : "has branch checked out", status);

        Assert.Equal(offered, FeatureActionEligibility.OffersMakeSafe(result, branch));
    }

    private static bool Has(DevCraft.Core.Api.Contracts.FeatureCard card, FeatureAction action) =>
        FeatureActionEligibility.Available(card).Contains(action);
}
