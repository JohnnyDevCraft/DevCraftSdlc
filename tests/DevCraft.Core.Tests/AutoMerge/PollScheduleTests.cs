using DevCraft.Core.Automation;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-305 (WI-145 R13): when a pull request is read again.</summary>
public sealed class PollScheduleTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(PullRequestReadFailure.NotSignedIn, 1, 900)]
    [InlineData(PullRequestReadFailure.RateLimited, 1, 900)]
    [InlineData(PullRequestReadFailure.Unreadable, 1, 60)]
    [InlineData(PullRequestReadFailure.Unreadable, 2, 120)]
    [InlineData(PullRequestReadFailure.TimedOut, 4, 480)]
    [InlineData(PullRequestReadFailure.NotFound, 5, 900)]
    [InlineData(PullRequestReadFailure.Unreadable, 500, 900)]
    public void AfterAFailure(PullRequestReadFailure failure, int failures, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), PollSchedule.AfterFailure(new PullRequestRead(null, failure, "x"), failures, Now));

    [Fact]
    public void ARateLimitWaitsForItsReset() =>
        Assert.Equal(TimeSpan.FromMinutes(22),
            PollSchedule.AfterFailure(new PullRequestRead(null, PullRequestReadFailure.RateLimited, "x", Now.AddMinutes(22)), 1, Now));

    [Fact]
    public void AfterARead()
    {
        var waiting = AutoMergeReasons.ReviewsOpen(["Security"]);
        var person = AutoMergeReasons.ReviewBlocking(["Security"]);

        Assert.Equal(TimeSpan.FromSeconds(60), PollSchedule.AfterRead(mergeableUnknown: false, 0, [AutoMergeReasons.Ready]));
        Assert.Equal(TimeSpan.FromSeconds(60), PollSchedule.AfterRead(false, 0, [person, waiting]));
        Assert.Equal(TimeSpan.FromMinutes(5), PollSchedule.AfterRead(false, 0, [person]));
        Assert.Equal(TimeSpan.FromSeconds(10), PollSchedule.AfterRead(true, 1, [waiting]));
        Assert.Equal(TimeSpan.FromSeconds(10), PollSchedule.AfterRead(true, 5, [waiting]));
        Assert.Equal(TimeSpan.FromSeconds(60), PollSchedule.AfterRead(true, 6, [waiting]));
    }
}
