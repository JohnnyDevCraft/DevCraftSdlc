using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class WorkItemErrorTests
{
    private static readonly DateTime At = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void SetError_SetsTextAndTime()
    {
        var item = new WorkItem();

        item.SetError("x", At);

        Assert.Equal("x", item.LastError);
        Assert.Equal(At, item.LastErrorAt);
    }

    [Fact]
    public void SetError_TruncatesTimeToWholeMicroseconds()
    {
        var item = new WorkItem();

        item.SetError("x", At.AddTicks(12_345_678));

        Assert.Equal(At.AddTicks(12_345_670), item.LastErrorAt);
    }

    [Fact]
    public void SetError_LeavesDismissedAtAlone()
    {
        var item = new WorkItem();
        item.SetError("x", At);
        item.DismissError(At.AddMinutes(1));

        item.SetError("y", At.AddMinutes(2));

        Assert.Equal(At, item.LastErrorDismissedAt);
    }

    [Fact]
    public void ClearError_ClearsTextAndTime()
    {
        var item = new WorkItem();
        item.SetError("x", At);

        item.ClearError();

        Assert.Null(item.LastError);
        Assert.Null(item.LastErrorAt);
    }

    [Fact]
    public void DismissError_RecordsTheTimeOfTheDismissedError()
    {
        var item = new WorkItem();
        item.SetError("x", At);

        item.DismissError(At.AddMinutes(1));

        Assert.Equal(At, item.LastErrorDismissedAt);
        Assert.True(item.LastErrorDismissed);
    }

    [Fact]
    public void LastErrorDismissed_FalseForANewErrorRaisedBeforeTheDismissalTime()
    {
        var item = new WorkItem();
        item.SetError("x", At);
        item.DismissError(At.AddMinutes(1));

        // Raised by the engine while the dismiss call was in flight: later than the dismissed error, earlier than "now".
        item.SetError("y", At.AddMilliseconds(1));

        Assert.False(item.LastErrorDismissed);
    }

    [Fact]
    public void DismissError_LegacyErrorWithNoTime_UsesTheDismissalTime()
    {
        var item = new WorkItem { LastError = "legacy" };

        item.DismissError(At.AddTicks(12_345_678));

        Assert.Equal(At.AddTicks(12_345_670), item.LastErrorDismissedAt);
    }

    [Fact]
    public void LastErrorDismissed_FalseWhenNeverDismissed()
    {
        var item = new WorkItem();
        item.SetError("x", At);

        Assert.False(item.LastErrorDismissed);
    }

    [Fact]
    public void LastErrorDismissed_TrueForLegacyErrorWithNoTime()
    {
        var item = new WorkItem { LastError = "legacy" };

        item.DismissError(At);

        Assert.True(item.LastErrorDismissed);
    }

    [Fact]
    public void LastErrorDismissed_FalseAfterANewErrorWithTheSameText()
    {
        var item = new WorkItem();
        item.SetError("x", At);
        item.DismissError(At.AddMinutes(1));

        item.SetError("x", At.AddMinutes(2));

        Assert.False(item.LastErrorDismissed);
    }
}
