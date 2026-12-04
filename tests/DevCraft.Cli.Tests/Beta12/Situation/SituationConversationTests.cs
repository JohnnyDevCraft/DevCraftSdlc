using DevCraft.Cli.Agents;
using DevCraft.Cli.Situation;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SituationConversationTests
{
    [Fact]
    public void ConversationHiddenWhenDisabled()
    {
        var config = new AppConfig();
        config.Situation.Enabled = false;
        var api = new FakeApi().On("GET", "/api/settings", config);
        var console = new FakeConsoleInteraction([], [SituationMenu.Back]);

        new SituationMenu(CliSessions.Create(api, console), launcher: null).Run();

        Assert.DoesNotContain(SituationMenu.Conversation, console.SelectChoices.Single());
    }

    [Fact]
    public void ConversationShownWhenEnabled()
    {
        var api = new FakeApi().On("GET", "/api/settings", new AppConfig());
        var console = new FakeConsoleInteraction([], [SituationMenu.Back]);

        new SituationMenu(CliSessions.Create(api, console), launcher: null).Run();

        Assert.Equal(
            [SituationMenu.ManagePeople, SituationMenu.ManageLogEntries, SituationMenu.ManageSummaries, SituationMenu.Conversation, Assist.AssistAction.Label, SituationMenu.Back],
            console.SelectChoices.Single());
    }

    [Fact]
    public void ConversationRefusesWhenCalledDirectlyWhileDisabled()
    {
        var config = new AppConfig();
        config.Situation.Enabled = false;
        var api = new FakeApi().On("GET", "/api/settings", config);
        var console = new FakeConsoleInteraction([]);
        var runner = new FakeInteractiveProcessRunner();

        new SituationConversation(CliSessions.Create(api, console), Launcher(runner, console)).Run();

        Assert.Empty(runner.Runs);
        Assert.Contains(console.StatusMessages, m => m.Contains("disabled", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ConversationPromptComesFromApiData()
    {
        var person = new Person { FirstName = "Ada", LastName = "Lovelace", Role = "Engineer" };
        var entry = new SALogEntry { Contents = "Reviewed the analytical engine plan", LogDate = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc) };
        var summary = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "A productive week", DateCreated = new DateTime(2026, 11, 29) };
        var api = new FakeApi()
            .On("GET", "/api/settings", new AppConfig())
            .On("GET", "/api/agent-instructions", new { text = "PREAMBLE TEXT\n\n" + DevCraftAgentPreamble.SituationalAwareness() })
            .On("GET", "/api/people", new[] { person })
            .On("GET", "/api/sa-log", new[] { entry })
            .On("GET", "/api/summaries", new[] { summary })
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude Code") });
        var console = new FakeConsoleInteraction([], ["Claude Code", "sonnet", "high"]);
        var runner = new FakeInteractiveProcessRunner();

        new SituationConversation(CliSessions.Create(api, console), Launcher(runner, console)).Run();

        var prompt = runner.Runs.Single().PromptText!;
        Assert.Contains("PREAMBLE TEXT", prompt);
        Assert.Contains("Ada Lovelace", prompt);
        Assert.Contains("Reviewed the analytical engine plan", prompt);
        Assert.Contains("A productive week", prompt);
    }

    private static InteractiveAgentLauncher Launcher(FakeInteractiveProcessRunner runner, FakeConsoleInteraction console) =>
        new(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console);
}
