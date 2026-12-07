using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.FeatureReads;

public class LogCursorTests
{
    private static readonly Guid Feature = Guid.NewGuid();
    private static readonly Guid Log = Guid.NewGuid();

    [Fact]
    public void AnIssuedCursorReadsBackItsPosition()
    {
        var cursor = LogCursor.CreateRandom();
        var date = new DateTime(2026, 3, 1, 12, 0, 0);

        var check = cursor.Read(cursor.Issue(Feature, "h", date, Log), Feature, "h", out var position);

        Assert.Equal(CursorCheck.Valid, check);
        Assert.Equal(new CursorPosition(date, Log), position);
    }

    [Fact]
    public void ANullDateSurvivesTheRoundTrip()
    {
        var cursor = LogCursor.CreateRandom();

        cursor.Read(cursor.Issue(Feature, "h", null, Log), Feature, "h", out var position);

        Assert.Null(position.Date);
    }

    [Fact]
    public void ACursorFromAnotherProcessHasExpired()
    {
        var token = LogCursor.CreateRandom().Issue(Feature, "h", null, Log);

        Assert.Equal(CursorCheck.Expired, LogCursor.CreateRandom().Read(token, Feature, "h", out _));
    }

    [Fact]
    public void ACursorForAnotherFilterIsInvalid()
    {
        var cursor = LogCursor.CreateRandom();

        Assert.Equal(CursorCheck.Invalid, cursor.Read(cursor.Issue(Feature, "h", null, Log), Feature, "other", out _));
    }
}
