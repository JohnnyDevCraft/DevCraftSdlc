using DevCraft.Cli.Menus;
using DevCraft.Cli.Settings;
using DevCraft.Core.Migration;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SituationImportCliTests
{
    [Fact]
    public void ShowsFullReportUnderSettings()
    {
        var report = new V1SituationReport
        {
            ProfileFolder = "/profile/.DevCraft",
            Scale = "weeks",
            PeopleAdded = 2,
            LogEntriesAdded = 5,
            SummariesAdded = 3,
            Skipped = 4,
            MarkedLegacy = 6,
            AlreadyRolledUp = 1,
            AlreadyRolledUpRecords = ["Weekly 2025-01-05 (abc)"],
            DerivedIds = 7,
            OrphanSummaries = 8,
            TopLevelSummaries = 9,
            Errors = ["summaries.json: bad row"],
        };
        var api = new FakeApi().On("POST", "/api/situation/import-v1", report);
        var console = new FakeConsoleInteraction([], [SettingsMenu.ImportSituationalAwarenessLogs, SettingsMenu.Back]);
        var session = CliSessions.Create(api, console);
        MainMenuSections.Wire(session.Screens);

        new MainMenu(session, MainMenuSections.Create()).RunEntry(MainMenu.Settings);

        Assert.Single(api.Sent("POST", "/api/situation/import-v1"));
        string[] expected =
        [
            "People added: 2", "Log entries added: 5", "Summaries added: 3", "Skipped (already imported): 4",
            "Marked legacy (summarized in Version 1): 6", "Already rolled up (link kept): 1", "  - Weekly 2025-01-05 (abc)",
            "Derived ids (no Version 1 RowId): 7", "Summaries no level of the weeks scale rolls up: 8",
            "Top level (terminal) summaries: 9", "Errors: 1", "  - summaries.json: bad row",
        ];
        Assert.All(expected, line => Assert.Contains(line, console.StatusMessages));
    }
}
