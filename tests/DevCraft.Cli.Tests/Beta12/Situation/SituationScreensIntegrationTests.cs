using DevCraft.Cli.Navigation;
using DevCraft.Cli.Situation;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12.Situation;

/// <summary>TEST-056 integration: what the CLI screens change is what the API's GET returns.</summary>
[Collection("Service")]
public sealed class SituationScreensIntegrationTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public SituationScreensIntegrationTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task CliChangesEqualApiGetResults()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var console = new FakeConsoleInteraction([], [SummariesScreen.EditContents, SummariesScreen.Back]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            [PersonForm.FirstName] = "Ada", [PersonForm.LastName] = tag, [PersonForm.Email] = "ada@example.test",
            [PersonForm.CellPhone] = "1", [PersonForm.HomePhone] = "2", [PersonForm.Company] = "C", [PersonForm.Division] = "D",
            [PersonForm.Role] = "R", [PersonForm.Relationship] = "Friend", [PersonForm.Active] = "Yes", [PersonForm.InactiveDate] = "",
        });
        new PeopleScreen(harness.Session(console)).Run();

        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [LogEntryForm.Date] = "2026-06-01 08:15", [LogEntryForm.ContextType] = "Task", [LogEntryForm.Contents] = $"Entry {tag}" });
        new LogEntriesScreen(harness.Session(console)).Run();

        var person = (await harness.Client.GetPeopleAsync()).Value!.Single(p => p.LastName == tag);
        Assert.Equal(("Ada", "ada@example.test", "1", "2", "C", "D", "R", "Friend", true),
            (person.FirstName, person.EmailAddress, person.CellPhone, person.HomePhone, person.Company, person.Division, person.Role, person.Relationship, person.Active));
        var entry = (await harness.Client.GetLogEntriesAsync(new(Contains: tag))).Value!.Single();
        Assert.Equal(LogContext.Task, entry.ContextType);
        Assert.Equal(new DateTime(2026, 6, 1, 8, 15, 0, DateTimeKind.Utc), DateTime.SpecifyKind(entry.LogDate, DateTimeKind.Utc));

        var summary = _factory.WithDb(db =>
        {
            var s = new LogSummary { SummaryType = SummaryType.Month, Contents = $"Summary {tag}" };
            db.LogSummaries.Add(s);
            db.SaveChanges();
            return s;
        });
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SituationFilterForm.Contains] = tag, [SituationFilterForm.From] = "", [SituationFilterForm.To] = "" });
        console.EnqueueNavigation(NavigationIntent.Open, summary.Id.ToString());
        console.EnqueueTextEdit($"Edited {tag}");
        new SummariesScreen(harness.Session(console)).Run();

        var after = (await harness.Client.GetSummaryAsync(summary.Id)).Value!;
        Assert.Equal($"Edited {tag}", after.Contents);
        Assert.Equal(SummaryType.Month, after.SummaryType);
    }
}
