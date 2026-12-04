namespace DevCraft.Cli.Agents;

/// <summary>
/// While alive, Ctrl+C cancels <see cref="Token"/> instead of ending the CLI, so the operator can stop a headless agent
/// run and return to the menu. Disposing restores the default Ctrl+C behavior.
/// </summary>
public sealed class CtrlCCancellation : IDisposable
{
    private readonly CancellationTokenSource _source = new();

    public CtrlCCancellation() => Console.CancelKeyPress += OnCancel;

    public CancellationToken Token => _source.Token;

    public void Dispose()
    {
        Console.CancelKeyPress -= OnCancel;
        _source.Dispose();
    }

    private void OnCancel(object? sender, ConsoleCancelEventArgs e)
    {
        e.Cancel = true;
        try
        {
            _source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run finished as Ctrl+C was pressed.
        }
    }
}
