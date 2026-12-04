namespace DevCraft.Cli.Tests;

/// <summary>
/// Edit Soul, now under DevCraft Settings (Beta 12 TASK-093). Moved from the deleted Configure DevCraft menu tests; it
/// no longer edits the soul's default agent, which is a service setting (TASK-095).
/// </summary>
public sealed class SoulEditCommandTests
{
    private static readonly SoulSetupAnswers SampleSoul = new("John", "I build software.", "Jarvis", "Be concise.", "codex");

    private static StartupContext Context(TestDirectory profileRoot)
    {
        string profile = Directory.CreateDirectory(Path.Combine(profileRoot.Path, ".DevCraft")).FullName;
        return new StartupContext(profileRoot.Path, profile, Path.Combine(profile, "soul.md"));
    }

    [Fact]
    public void EditSoulPrefillsExistingAnswers()
    {
        using TestDirectory profileRoot = new();
        StartupContext context = Context(profileRoot);
        SoulFileWriter.Write(context.SoulFilePath, SampleSoul);
        FakeConsoleInteraction console = new([]);
        console.EnqueueValueEdit("John");
        console.EnqueueTextEdit("I build and design software.");

        SoulEditCommand.Run(context, console);

        Assert.Equal(["John", "Jarvis"], console.ValueEditInitialValues);
        Assert.Equal(["I build software.", "Be concise."], console.TextEditInitialTexts);
        Assert.Empty(console.AskPrompts);
        Assert.Equal("I build and design software.", SoulAnswersStore.Read(context.SoulFilePath).WorkAndAssistanceContext);
        Assert.Contains("Soul updated.", console.StatusMessages);
    }

    [Fact]
    public void EditSoulSavingUnchangedLeavesFileContentEqual()
    {
        using TestDirectory profileRoot = new();
        StartupContext context = Context(profileRoot);
        SoulFileWriter.Write(context.SoulFilePath, SampleSoul);
        string before = File.ReadAllText(context.SoulFilePath);

        SoulEditCommand.Run(context, new FakeConsoleInteraction([]));

        Assert.Equal(before, File.ReadAllText(context.SoulFilePath));
    }

    [Fact]
    public void EditSoulCancelDoesNotWrite()
    {
        using TestDirectory profileRoot = new();
        StartupContext context = Context(profileRoot);
        SoulFileWriter.Write(context.SoulFilePath, SampleSoul);
        string before = File.ReadAllText(context.SoulFilePath);
        FakeConsoleInteraction console = new([]);
        console.EnqueueValueEdit("Changed", saved: false);

        SoulEditCommand.Run(context, console);

        Assert.Equal(before, File.ReadAllText(context.SoulFilePath));
        Assert.Contains("Soul was not changed.", console.StatusMessages);
    }

    [Fact]
    public void EditSoulMissingFileReportsAndDoesNotCreate()
    {
        using TestDirectory profileRoot = new();
        StartupContext context = Context(profileRoot);
        FakeConsoleInteraction console = new([]);

        SoulEditCommand.Run(context, console);

        Assert.False(File.Exists(context.SoulFilePath));
        Assert.Contains(console.StatusMessages, message => message.StartsWith("No soul.md found", StringComparison.Ordinal));
        Assert.Empty(console.ValueEditTitles);
    }

    [Fact]
    public void EditSoulDoesNotEditTheDefaultAgent()
    {
        using TestDirectory profileRoot = new();
        StartupContext context = Context(profileRoot);
        SoulFileWriter.Write(context.SoulFilePath, SampleSoul);
        FakeConsoleInteraction console = new([]);
        console.EnqueueValueEdit("Johnny");

        SoulEditCommand.Run(context, console);

        Assert.Empty(console.SelectTitles);
        Assert.Equal("codex", SoulAnswersStore.Read(context.SoulFilePath).DefaultTerminalAgent);
        Assert.Equal("Johnny", SoulAnswersStore.Read(context.SoulFilePath).OperatorName);
    }
}
