using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>A headless agent that never answers: it waits until its token is cancelled, as a hung agent would.</summary>
public sealed class HangingShellRunner : IShellRunner
{
    public bool Cancelled { get; private set; }

    public async Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Cancelled = true;
            throw;
        }

        return new ShellResult(0, "", "");
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
