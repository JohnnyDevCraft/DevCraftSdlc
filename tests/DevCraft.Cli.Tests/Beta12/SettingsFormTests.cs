using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-061: every R8.1 setting is on a pre-filled EditFields form, grouped as in the UI.</summary>
public sealed class SettingsFormTests
{
    /// <summary>The R8.1 list, as JSON paths, with the value the form must show for <see cref="SettingsTestData.Settings"/>.</summary>
    public static TheoryData<string, string> SpecFields => new()
    {
        { "dataFolder", "/data/devcraft" },
        { "api.port", "5517" },
        { "featureTypes", "enabler, bug, story" },
        { "database.provider", "SqlServer" },
        { "database.connectionString", "Server=db.local;Database=devcraft;User Id=dev;Password=" + ConnectionStringMask.Mask + ";" },
        { "automation.maxConcurrentAgents", "2" },
        { "automation.agentTimeoutMinutes", "60" },
        { "automation.maxBlockResolutionAttempts", "3" },
        { "automation.loopIntervalSeconds", "60" },
        { "automation.autoMergeEnabled", "no" },
        { "builtInAgents.system", "Claude" },
        { "builtInAgents.model", "sonnet" },
        { "builtInAgents.thinkingLevel", "medium" },
        { "situation.summaryAgent.system", "" },
        { "situation.summaryAgent.model", "" },
        { "situation.summaryAgent.thinkingLevel", "" },
        { "git.branchTemplate", "{user}/{type}/{ticket}-{description}" },
        { "git.baseBranch", "main" },
        { "git.branchVariables", "user=john" },
        { "shell.executable", "/bin/zsh" },
        { "terminal.default", "terminal" },
        { "editor.vsCode.id", "vscode:/Applications/Visual Studio Code.app" },
        { "situation.scale", "weeks" },
        { "situation.enabled", "yes" },
        { "announce.enabled", "no" },
    };

    [Theory]
    [MemberData(nameof(SpecFields))]
    public void AllSpecFieldsPresentAndPrefilled(string path, string shown)
    {
        var api = SettingsTestData.Api();
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string>(), saved: false);

        new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(path));

        var field = Assert.Single(console.FieldEditFields.Single(), f => f.Key == path);
        Assert.Equal(shown, field.InitialValue);
        Assert.Empty(console.AskPrompts);
        Assert.Empty(api.Sent("PUT", "/api/settings"));
    }

    [Fact]
    public void GroupsMirrorTheUi()
    {
        Assert.Equal(
            ["General", "Database", "Automation", "WorkItem Init agent", "Summary agent", "Git", "Shell & situation", "DevCraft Announce"],
            SettingsGroups.All.Select(g => g.Title));
        Assert.Equal(SpecFields.Count(), SettingsGroups.All.Sum(g => g.Fields.Count));
    }

    [Fact]
    public void EditSettingsMenuOpensEachGroupWithEditFields()
    {
        var api = SettingsTestData.Api();
        var console = new FakeConsoleInteraction([], [.. SettingsGroups.All.Select(g => g.Title), "Back"]);
        foreach (var _ in SettingsGroups.All)
        {
            console.EnqueueFieldEdit(new Dictionary<string, string>(), saved: false);
        }

        new SettingsEditor(CliSessions.Create(api, console), () => null).Run();

        Assert.Equal(SettingsGroups.All.Count, console.FieldEditTitles.Count);
        Assert.Empty(console.AskPrompts);
    }

    /// <summary>WI-133 TASK-043: the attempt limit sits next to the timeout, minimum 0, and needs a restart.</summary>
    [Fact]
    public void AutomationGroup_HasMaxBlockResolutionAttempts_Min0_NeedsRestart()
    {
        var fields = SettingsGroups.All.Single(g => g.Title == "Automation").Fields.ToList();
        var index = fields.FindIndex(f => f.Path == "automation.maxBlockResolutionAttempts");

        Assert.Equal("automation.agentTimeoutMinutes", fields[index - 1].Path);
        var field = fields[index];
        Assert.Equal((SettingsFieldKind.Integer, 0, true), (field.Kind, field.Minimum, field.NeedsRestart));
        Assert.Contains("every managed Feature run", fields[index - 1].Label);
    }
}
