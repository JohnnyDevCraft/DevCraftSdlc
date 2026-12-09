using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Workflow;

public class IterationDeriverTests
{
    private static readonly DateTime T0 = new(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);

    private static List<IterationDeriver.Entry> History(params (LogType Type, FeatureStatus Status)[] entries) =>
        entries.Select((e, i) => new IterationDeriver.Entry(e.Type, e.Status, T0.AddMinutes(i))).ToList();

    [Fact]
    public void ProvesIterationsForConsistentDatedHistory()
    {
        var history = History(
            (LogType.Complete, FeatureStatus.Discovery),
            (LogType.Complete, FeatureStatus.Analysis),
            (LogType.Block, FeatureStatus.Implementation),
            (LogType.Comment, FeatureStatus.Blocked),
            (LogType.Complete, FeatureStatus.Implementation),
            (LogType.Comment, FeatureStatus.Approval),
            (LogType.Comment, FeatureStatus.Approval),
            (LogType.Start, FeatureStatus.Implementation));

        var result = IterationDeriver.Derive(history, FeatureStatus.Implementation);

        Assert.NotNull(result);
        Assert.Equal(new int?[] { null, null, 1, 1, 1, 1, 2, 2 }, result.Entries);
        Assert.Equal(2, result.Current);
    }

    [Fact]
    public void ReturnWithNoLaterEntryUsesCurrentStatus()
    {
        var history = History(
            (LogType.Complete, FeatureStatus.Analysis),
            (LogType.Complete, FeatureStatus.Implementation),
            (LogType.Comment, FeatureStatus.Approval));

        var result = IterationDeriver.Derive(history, FeatureStatus.Implementation);

        Assert.Equal(new int?[] { null, 1, 2 }, result!.Entries);
        Assert.Equal(2, result.Current);
    }

    [Fact]
    public void BlockedInApprovalIsNotAReturn()
    {
        var history = History(
            (LogType.Complete, FeatureStatus.Analysis),
            (LogType.Complete, FeatureStatus.Implementation),
            (LogType.Block, FeatureStatus.Approval),
            (LogType.Comment, FeatureStatus.Blocked));

        var result = IterationDeriver.Derive(history, FeatureStatus.Approval);

        Assert.Equal(1, result!.Current);
    }

    [Fact]
    public void UndatedHistoryIsUnknown()
    {
        var history = History((LogType.Complete, FeatureStatus.Analysis), (LogType.Comment, FeatureStatus.Implementation));
        history[1] = history[1] with { LogDate = null };

        Assert.Null(IterationDeriver.Derive(history, FeatureStatus.Implementation));
    }

    [Fact]
    public void ImplementationWithoutEnteringFromAnalysisIsUnknown()
    {
        var history = History((LogType.Comment, FeatureStatus.Implementation), (LogType.Complete, FeatureStatus.Implementation));

        Assert.Null(IterationDeriver.Derive(history, FeatureStatus.Approval));
    }

    [Fact]
    public void ReturnWithoutReturnCommentIsUnknown()
    {
        var history = History(
            (LogType.Complete, FeatureStatus.Analysis),
            (LogType.Complete, FeatureStatus.Implementation),
            (LogType.Start, FeatureStatus.Implementation));

        Assert.Null(IterationDeriver.Derive(history, FeatureStatus.Implementation));
    }

    [Fact]
    public void FeatureBeforeImplementationHasNoIteration()
    {
        var result = IterationDeriver.Derive(History((LogType.Complete, FeatureStatus.Discovery)), FeatureStatus.Clarification);

        Assert.Null(result!.Current);
    }
}
