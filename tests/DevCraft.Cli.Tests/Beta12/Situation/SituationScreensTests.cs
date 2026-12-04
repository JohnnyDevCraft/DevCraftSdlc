using System.Text.Json.Nodes;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Situation;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SituationScreensTests
{
    [Fact]
    public void PeopleCrudAllFields()
    {
        var existing = new Person { FirstName = "Ada", LastName = "Lovelace", EmailAddress = "ada@example.test", Active = true };
        var api = new FakeApi()
            .On("GET", "/api/people", new[] { existing })
            .On("POST", "/api/people", existing)
            .On("PUT", $"/api/people/{existing.Id}", existing)
            .On("DELETE", $"/api/people/{existing.Id}", new { ok = true });
        var console = new FakeConsoleInteraction([], [PeopleScreen.Edit, "Back", PeopleScreen.Delete, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(PersonValues("Grace", "Hopper", active: "No", inactiveDate: "2026-03-04"));
        console.EnqueueNavigation(NavigationIntent.Open, existing.Id.ToString());
        console.EnqueueFieldEdit(PersonValues("Ada", "King", active: "Yes", inactiveDate: ""));
        console.EnqueueNavigation(NavigationIntent.Open, existing.Id.ToString());

        new PeopleScreen(CliSessions.Create(api, console)).Run();

        var created = JsonNode.Parse(api.Sent("POST", "/api/people").Single().Body!)!;
        Assert.Equal("Grace", created["firstName"]!.GetValue<string>());
        Assert.Equal("Hopper", created["lastName"]!.GetValue<string>());
        Assert.Equal("grace@example.test", created["emailAddress"]!.GetValue<string>());
        Assert.Equal("555-0100", created["cellPhone"]!.GetValue<string>());
        Assert.Equal("555-0101", created["homePhone"]!.GetValue<string>());
        Assert.Equal("Navy", created["company"]!.GetValue<string>());
        Assert.Equal("Computing", created["division"]!.GetValue<string>());
        Assert.Equal("Rear Admiral", created["role"]!.GetValue<string>());
        Assert.Equal("Mentor", created["relationship"]!.GetValue<string>());
        Assert.False(created["active"]!.GetValue<bool>());
        Assert.StartsWith("2026-03-04", created["inactiveDate"]!.GetValue<string>());
        var updated = JsonNode.Parse(api.Sent("PUT", $"/api/people/{existing.Id}").Single().Body!)!;
        Assert.Equal("King", updated["lastName"]!.GetValue<string>());
        Assert.True(updated["active"]!.GetValue<bool>());
        Assert.Null(updated["inactiveDate"]);
        Assert.Single(api.Sent("DELETE", $"/api/people/{existing.Id}"));
        var editForm = console.FieldEditFields[1];
        Assert.Equal("Lovelace", editForm.Single(f => f.Key == PersonForm.LastName).InitialValue);
        Assert.Equal("ada@example.test", editForm.Single(f => f.Key == PersonForm.Email).InitialValue);
    }

    [Fact]
    public void EntriesCrudSearchDateFilter()
    {
        var entry = new SALogEntry { LogDate = new DateTime(2026, 5, 6, 9, 0, 0, DateTimeKind.Utc), Contents = "Stand up", ContextType = LogContext.Meeting };
        var api = new FakeApi()
            .On("GET", "/api/sa-log*", new[] { entry })
            .On("POST", "/api/sa-log", entry)
            .On("PUT", $"/api/sa-log/{entry.Id}", entry)
            .On("DELETE", $"/api/sa-log/{entry.Id}", new { ok = true });
        var console = new FakeConsoleInteraction([], [LogEntriesScreen.Edit, "Back", LogEntriesScreen.Delete, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SituationFilterForm.Contains] = "stand", [SituationFilterForm.From] = "2026-05-01", [SituationFilterForm.To] = "2026-05-31" });
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [LogEntryForm.Date] = "2026-05-07 10:30", [LogEntryForm.ContextType] = "Project", [LogEntryForm.Contents] = "Shipped beta" });
        console.EnqueueNavigation(NavigationIntent.Open, entry.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { [LogEntryForm.Date] = "2026-05-06 09:00", [LogEntryForm.ContextType] = "Meeting" });
        console.EnqueueTextEdit("Stand up, longer");
        console.EnqueueNavigation(NavigationIntent.Open, entry.Id.ToString());

        new LogEntriesScreen(CliSessions.Create(api, console)).Run();

        Assert.Contains(api.Requests, r => r.Method == "GET" && r.Path == "/api/sa-log?contains=stand&from=2026-05-01&to=2026-05-31");
        var created = JsonNode.Parse(api.Sent("POST", "/api/sa-log").Single().Body!)!;
        Assert.Equal("Shipped beta", created["contents"]!.GetValue<string>());
        Assert.Equal("Project", created["contextType"]!.GetValue<string>());
        Assert.StartsWith("2026-05-07T10:30", created["logDate"]!.GetValue<string>());
        var updated = JsonNode.Parse(api.Sent("PUT", $"/api/sa-log/{entry.Id}").Single().Body!)!;
        Assert.Equal("Stand up, longer", updated["contents"]!.GetValue<string>());
        Assert.Single(api.Sent("DELETE", $"/api/sa-log/{entry.Id}"));
        Assert.Equal("Stand up", console.TextEditInitialTexts.Single());
    }

    [Fact]
    public void EntryContextEditKeepsMultiLineContents()
    {
        var entry = new SALogEntry { LogDate = new DateTime(2026, 5, 6, 9, 0, 0, DateTimeKind.Utc), Contents = "Line one\nLine two\nLine three", ContextType = LogContext.Meeting };
        var api = new FakeApi()
            .On("GET", "/api/sa-log*", new[] { entry })
            .On("PUT", $"/api/sa-log/{entry.Id}", entry);
        var console = new FakeConsoleInteraction([], [LogEntriesScreen.Edit, "Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, entry.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { [LogEntryForm.Date] = "2026-05-06 09:00", [LogEntryForm.ContextType] = "Task" });

        new LogEntriesScreen(CliSessions.Create(api, console)).Run();

        var updated = JsonNode.Parse(api.Sent("PUT", $"/api/sa-log/{entry.Id}").Single().Body!)!;
        Assert.Equal("Task", updated["contextType"]!.GetValue<string>());
        Assert.Equal("Line one\nLine two\nLine three", updated["contents"]!.GetValue<string>());
        Assert.DoesNotContain(console.FieldEditFields[0], f => f.Key == LogEntryForm.Contents);
        Assert.Equal("Line one\nLine two\nLine three", console.TextEditInitialTexts.Single());
    }

    [Fact]
    public void EntryDefaultsGeneral()
    {
        var api = new FakeApi().On("GET", "/api/sa-log*", Array.Empty<SALogEntry>()).On("POST", "/api/sa-log", new SALogEntry());
        var console = new FakeConsoleInteraction([]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [LogEntryForm.Date] = "", [LogEntryForm.ContextType] = "", [LogEntryForm.Contents] = "Lunch with Sam" });

        new LogEntriesScreen(CliSessions.Create(api, console)).Run();

        Assert.Equal("General", console.FieldEditFields[0].Single(f => f.Key == LogEntryForm.ContextType).InitialValue);
        var created = JsonNode.Parse(api.Sent("POST", "/api/sa-log").Single().Body!)!;
        Assert.Equal("General", created["contextType"]!.GetValue<string>());
    }

    [Fact]
    public void EntryShowsLegacyState()
    {
        var legacy = new SALogEntry { Contents = "old", LegacySummarized = true };
        var linked = new SALogEntry { Contents = "linked", SummaryId = Guid.NewGuid() };
        var open = new SALogEntry { Contents = "open" };
        var api = new FakeApi().On("GET", "/api/sa-log*", new[] { legacy, linked, open });
        var console = new FakeConsoleInteraction([]);

        new LogEntriesScreen(CliSessions.Create(api, console)).Run();

        var items = console.NavigationOptions.Single().Items;
        Assert.EndsWith(RolledUpState.Legacy, items.Single(i => i.Id == legacy.Id.ToString()).Label);
        Assert.EndsWith(RolledUpState.Yes, items.Single(i => i.Id == linked.Id.ToString()).Label);
        Assert.DoesNotContain(RolledUpState.Legacy, items.Single(i => i.Id == open.Id.ToString()).Label);
        Assert.DoesNotContain(RolledUpState.Yes, items.Single(i => i.Id == open.Id.ToString()).Label);
    }

    [Fact]
    public void SummaryShowsLegacyState()
    {
        var legacy = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "old", LegacySummarized = true };
        var linked = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "linked", SummaryId = Guid.NewGuid() };
        var api = Summaries(legacy, linked).On("GET", "/api/runs", Array.Empty<AgentRun>());
        var console = new FakeConsoleInteraction([], ["Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, legacy.Id.ToString());

        new SummariesScreen(CliSessions.Create(api, console)).Run();

        var items = console.NavigationOptions[0].Items;
        Assert.EndsWith(RolledUpState.Legacy, items.Single(i => i.Id == legacy.Id.ToString()).Label);
        Assert.EndsWith(RolledUpState.Yes, items.Single(i => i.Id == linked.Id.ToString()).Label);
        Assert.Contains(console.StatusMessages, m => m == $"Rolled up: {RolledUpState.Legacy}");
    }

    [Fact]
    public void SummaryViewShowsFullContents()
    {
        var contents = string.Join("\n", Enumerable.Range(1, 40).Select(i => $"Line {i} of a long summary that keeps going past any preview width."));
        var summary = new LogSummary { SummaryType = SummaryType.Month, Contents = contents, CoveredFrom = new DateTime(2026, 1, 1), CoveredTo = new DateTime(2026, 1, 31) };
        var api = Summaries(summary).On("GET", "/api/runs", Array.Empty<AgentRun>());
        var console = new FakeConsoleInteraction([], ["Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, summary.Id.ToString());

        new SummariesScreen(CliSessions.Create(api, console)).Run();

        Assert.Contains(console.StatusMessages, m => m == contents);
        Assert.Contains(console.StatusMessages, m => m == "Covers: 2026-01-01 to 2026-01-31");
        Assert.Contains(console.StatusMessages, m => m == "Type: Month");
    }

    [Fact]
    public void SummaryEditPutsContentsAndKeepsType()
    {
        var summary = new LogSummary { SummaryType = SummaryType.Quarterly, Contents = "before" };
        var api = Summaries(summary).On("GET", "/api/runs", Array.Empty<AgentRun>()).On("PUT", $"/api/summaries/{summary.Id}", summary);
        var console = new FakeConsoleInteraction([], [SummariesScreen.EditContents, "Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, summary.Id.ToString());
        console.EnqueueTextEdit("after");

        new SummariesScreen(CliSessions.Create(api, console)).Run();

        Assert.Equal("before", console.TextEditInitialTexts.Single());
        var body = JsonNode.Parse(api.Sent("PUT", $"/api/summaries/{summary.Id}").Single().Body!)!;
        Assert.Equal("after", body["contents"]!.GetValue<string>());
        Assert.Equal("Quarterly", body["summaryType"]!.GetValue<string>());
        Assert.Empty(console.FieldEditTitles);
    }

    [Fact]
    public void SummarySourcesDrillDown()
    {
        var month = new LogSummary { SummaryType = SummaryType.Month, Contents = "month" };
        var week = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "week contents", SummaryId = month.Id };
        var entry = new SALogEntry { Contents = "entry contents", SummaryId = month.Id };
        var api = Summaries(month)
            .On("GET", $"/api/summaries?summaryId={month.Id}", new[] { week })
            .On("GET", $"/api/sa-log?summaryId={month.Id}", new[] { entry })
            .On("GET", $"/api/summaries?summaryId={week.Id}", Array.Empty<LogSummary>())
            .On("GET", $"/api/sa-log?summaryId={week.Id}", Array.Empty<SALogEntry>())
            .On("GET", "/api/runs", Array.Empty<AgentRun>());
        var console = new FakeConsoleInteraction([], [SummariesScreen.Sources, "Back", "Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, month.Id.ToString());
        console.EnqueueNavigation(NavigationIntent.Open, week.Id.ToString());

        new SummariesScreen(CliSessions.Create(api, console)).Run();

        var sources = console.NavigationOptions[1];
        Assert.Contains(sources.Items, i => i.Id == week.Id.ToString());
        Assert.Contains(sources.Items, i => i.Id == entry.Id.ToString());
        Assert.Contains(console.StatusMessages, m => m == "week contents");
    }

    [Fact]
    public void SummaryLatestRunStatusForLevel()
    {
        var summary = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "w" };
        var older = SummaryRun(SummaryType.Weekly, new DateTime(2026, 4, 1, 8, 0, 0, DateTimeKind.Utc), AgentRunOutcome.Failed);
        var latest = SummaryRun(SummaryType.Weekly, new DateTime(2026, 4, 2, 8, 0, 0, DateTimeKind.Utc), AgentRunOutcome.Completed);
        var otherLevel = SummaryRun(SummaryType.Month, new DateTime(2026, 4, 3, 8, 0, 0, DateTimeKind.Utc), AgentRunOutcome.Failed);
        var otherKind = new AgentRun { Kind = AgentRunKind.Review, StartedAt = new DateTime(2026, 4, 4, 8, 0, 0, DateTimeKind.Utc) };
        var api = Summaries(summary).On("GET", "/api/runs", new[] { otherKind, otherLevel, latest, older });
        var console = new FakeConsoleInteraction([], ["Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, summary.Id.ToString());

        new SummariesScreen(CliSessions.Create(api, console)).Run();

        var status = Assert.Single(console.StatusMessages, m => m.StartsWith("Latest Weekly summarize run:", StringComparison.Ordinal));
        Assert.Contains("2026-04-02", status);
        Assert.Contains("Completed", status);
    }

    [Fact]
    public void SummaryLatestRunStatusSaysNoRecentRun()
    {
        var summary = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "w" };
        var api = Summaries(summary).On("GET", "/api/runs", Array.Empty<AgentRun>());
        var console = new FakeConsoleInteraction([], ["Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, summary.Id.ToString());

        new SummariesScreen(CliSessions.Create(api, console)).Run();

        Assert.Contains(console.StatusMessages, m => m == "Latest Weekly summarize run: No recent run");
    }

    private static FakeApi Summaries(params LogSummary[] summaries)
    {
        var api = new FakeApi().On("GET", "/api/summaries", summaries);
        foreach (var summary in summaries)
        {
            api.On("GET", $"/api/summaries/{summary.Id}", summary);
        }

        return api;
    }

    private static AgentRun SummaryRun(SummaryType level, DateTime started, AgentRunOutcome outcome) => new()
    {
        Kind = AgentRunKind.Summary,
        StartedAt = started,
        EndedAt = started.AddMinutes(5),
        Outcome = outcome,
        Reported = true,
        Payload = new SummaryRunPayload(level, "weeks", level == SummaryType.Weekly, []).ToJson(),
    };

    private static Dictionary<string, string> PersonValues(string first, string last, string active, string inactiveDate) => new()
    {
        [PersonForm.FirstName] = first,
        [PersonForm.LastName] = last,
        [PersonForm.Email] = $"{first.ToLowerInvariant()}@example.test",
        [PersonForm.CellPhone] = "555-0100",
        [PersonForm.HomePhone] = "555-0101",
        [PersonForm.Company] = "Navy",
        [PersonForm.Division] = "Computing",
        [PersonForm.Role] = "Rear Admiral",
        [PersonForm.Relationship] = "Mentor",
        [PersonForm.Active] = active,
        [PersonForm.InactiveDate] = inactiveDate,
    };
}
