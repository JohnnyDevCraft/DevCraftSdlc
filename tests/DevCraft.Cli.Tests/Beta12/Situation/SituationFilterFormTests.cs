using DevCraft.Cli.Situation;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SituationFilterFormTests
{
    [Fact]
    public void RejectsFromLaterThanTo()
    {
        var values = new Dictionary<string, string> { [SituationFilterForm.From] = "2026-05-31", [SituationFilterForm.To] = "2026-05-01" };

        var (query, error) = SituationFilterForm.Read(values);

        Assert.Null(query);
        Assert.Equal("From must not be later than To.", error);
    }

    [Fact]
    public void LabelsDatesAsUtc()
    {
        var fields = SituationFilterForm.Options("Search", new SituationQuery()).Fields;

        Assert.Equal("From (yyyy-MM-dd, UTC)", fields.Single(f => f.Key == SituationFilterForm.From).Label);
        Assert.Equal("To (yyyy-MM-dd, UTC)", fields.Single(f => f.Key == SituationFilterForm.To).Label);
    }
}
