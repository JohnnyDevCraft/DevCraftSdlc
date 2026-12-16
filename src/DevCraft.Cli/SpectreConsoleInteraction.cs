using DevCraft.Cli.Navigation;
using Spectre.Console;

namespace DevCraft.Cli;

public sealed class SpectreConsoleInteraction : IConsoleInteraction
{
    public void WriteStatus(string message)
    {
        AnsiConsole.WriteLine(message);
    }

    public void ShowStartupStage(string message)
    {
        DrawShell();
        AnsiConsole
            .Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("green"))
            .Start(Markup.Escape(message), _ => Thread.Sleep(150));
    }

    // A menu loop calls this when control returns to it, which is when a command has finished,
    // so the header re-reads the branch here. Redraws inside a prompt use DrawShell and run no git.
    public void ShowMenuShell()
    {
        CliHeaderContextCache.Refresh();
        DrawShell();
    }

    private static void DrawShell()
    {
        AnsiConsole.Clear();
        ConsoleLogoWriter.Write(CliLogoRenderer.Create());
        AnsiConsole.Write(new Rule().RuleStyle("grey"));
    }

    public string Ask(string prompt)
    {
        DrawShell();

        return AnsiConsole.Ask<string>(Markup.Escape(prompt));
    }

    public void WaitForEnter(string prompt)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.Prompt(new TextPrompt<string>(Markup.Escape(prompt)).AllowEmpty());
    }

    public FieldEditResult EditFields(FieldEditOptions options)
    {
        DrawShell();

        return TerminalGuiFieldEditor.Edit(options);
    }

    public ValueEditResult EditValue(string title, string label, string initialValue, bool required = false)
    {
        const string Key = "value";
        FieldEditResult result = EditFields(new FieldEditOptions(
            title,
            [new FieldEditField(Key, label, initialValue, required)]));

        return new ValueEditResult(result.Saved, result.Values.GetValueOrDefault(Key, initialValue));
    }

    public TextEditResult EditText(TextEditOptions options)
    {
        DrawShell();

        return TerminalGuiTextEditor.Edit(options);
    }

    // Choices are operator data (names, held-record labels such as "Spec [Rejected, 1 attempt]"), never markup: the
    // converter escapes what is shown, and the prompt still returns the raw string (WI-151 review iteration 2, B1).
    public string Select(string title, IReadOnlyList<string> choices)
    {
        DrawShell();

        return AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title(Markup.Escape(title))
                .UseConverter(Markup.Escape)
                .AddChoices(choices));
    }

    public IReadOnlyList<string> SelectMany(string title, IReadOnlyList<string> choices)
    {
        DrawShell();

        return AnsiConsole.Prompt(
            new MultiSelectionPrompt<string>()
                .Title(Markup.Escape(title))
                .NotRequired()
                .InstructionsText("[grey](Space to select, Enter to confirm)[/]")
                .UseConverter(Markup.Escape)
                .AddChoices(choices));
    }

    public T RunStatus<T>(string message, Func<T> action)
    {
        return AnsiConsole
            .Status()
            .Spinner(Spinner.Known.Dots)
            .SpinnerStyle(Style.Parse("green"))
            .Start(Markup.Escape(message), _ => action());
    }

    public NavigationResult NavigateList(NavigationListOptions options)
    {
        DrawShell();

        return TerminalGuiNavigableList.Show(options);
    }
}
