using Spectre.Console;

namespace DevCraft.Cli.Tests;

/// <summary>Console input that replays a fixed sequence of keys, so a real Spectre prompt can be driven in a test.</summary>
internal sealed class ScriptedConsoleInput(params ConsoleKey[] keys) : IAnsiConsoleInput
{
    private readonly Queue<ConsoleKey> _keys = new(keys);

    public bool IsKeyAvailable() => _keys.Count > 0;

    public ConsoleKeyInfo? ReadKey(bool intercept)
    {
        if (_keys.Count == 0)
        {
            throw new InvalidOperationException("The scripted input ran out of keys.");
        }

        var key = _keys.Dequeue();
        var character = key switch
        {
            ConsoleKey.Enter => '\r',
            ConsoleKey.Spacebar => ' ',
            _ => '\0',
        };
        return new ConsoleKeyInfo(character, key, shift: false, alt: false, control: false);
    }

    public Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken) =>
        Task.FromResult(ReadKey(intercept));
}
