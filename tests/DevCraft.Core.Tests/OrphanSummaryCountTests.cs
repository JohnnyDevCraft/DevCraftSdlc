using DevCraft.Core.Configuration;
using DevCraft.Core.Migration;

namespace DevCraft.Core.Tests;

/// <summary>The import report counts uncompressed summaries no level of the scale rolls up; the top level is separate (R7.14, AN-19).</summary>
public sealed class OrphanSummaryCountTests : IDisposable
{
    private static readonly DateTime Day = new(2026, 10, 11, 0, 0, 0, DateTimeKind.Utc);
    private readonly TestDirectory _directory = new();

    private static readonly V1SituationRow[] AllTypes =
    [
        new("s-day", Day, "d", "day", false),
        new("s-week", Day, "w", "week", false),
        new("s-sprint", Day, "s", "sprint", false),
        new("s-month", Day, "m", "month", false),
        new("s-quarter", Day, "q", "quarter", false),
        new("s-year", Day, "y", "year", false),
        new("s-old-day", Day, "compressed day", "day", true),
    ];

    private V1SituationReport Import(string scale)
    {
        using var db = _directory.CreateContext();
        return new V1SituationRowMapper(db, scale).Apply(new V1SituationRows([], [], AllTypes));
    }

    [Fact]
    public void WeeksScaleCountsSprintAndDaily()
    {
        var report = Import(SituationSettings.Weeks);

        Assert.Equal(2, report.OrphanSummaries);
    }

    [Fact]
    public void SprintScaleCountsWeeklyMonthDaily()
    {
        var report = Import(SituationSettings.Sprint);

        Assert.Equal(3, report.OrphanSummaries);
    }

    [Fact]
    public void AnnuallyReportedSeparatelyNotAsOrphan()
    {
        var weeks = Import(SituationSettings.Weeks);

        Assert.Equal(1, weeks.TopLevelSummaries);
        Assert.Equal(2, weeks.OrphanSummaries);
    }

    public void Dispose() => _directory.Dispose();
}
