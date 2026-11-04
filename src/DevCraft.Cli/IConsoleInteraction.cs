namespace DevCraft.Cli;

public interface IConsoleInteraction
{
    void WriteStatus(string message);

    void ShowStartupStage(string message);

    // Menu loops call this each time control returns to them, after a command has finished.
    // It re-reads the git branch for the header before drawing it.
    void ShowMenuShell();

    string Ask(string prompt);

    void WaitForEnter(string prompt);

    FieldEditResult EditFields(FieldEditOptions options);

    ValueEditResult EditValue(string title, string label, string initialValue, bool required = false);

    TextEditResult EditText(TextEditOptions options);

    string Select(string title, IReadOnlyList<string> choices);

    IReadOnlyList<string> SelectMany(string title, IReadOnlyList<string> choices);

    T RunStatus<T>(string message, Func<T> action);
}
