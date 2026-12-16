using Spectre.Console;
using Spectre.Console.Rendering;

namespace DevCraft.Cli.Tests;

/// <summary>
/// A real, interactive Spectre console that renders to text and reads scripted keys, so prompts parse and render their
/// choices exactly as they do in a terminal (unlike <c>FakeConsoleInteraction</c>, which never renders markup).
/// </summary>
internal sealed class ScriptedAnsiConsole : IAnsiConsole
{
    private readonly IAnsiConsole _inner;

    public ScriptedAnsiConsole(TextWriter output, params ConsoleKey[] keys)
    {
        _inner = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.Yes,
            Out = new AnsiConsoleOutput(output),
        });
        _inner.Profile.Width = 200;
        _inner.Profile.Height = 60;
        _inner.Profile.Capabilities.Interactive = true;
        Input = new ScriptedConsoleInput(keys);
    }

    public Profile Profile => _inner.Profile;

    public IAnsiConsoleCursor Cursor => _inner.Cursor;

    public IAnsiConsoleInput Input { get; }

    public IExclusivityMode ExclusivityMode => _inner.ExclusivityMode;

    public RenderPipeline Pipeline => _inner.Pipeline;

    public void Clear(bool home) => _inner.Clear(home);

    public void Write(IRenderable renderable) => _inner.Write(renderable);

    public void WriteAnsi(Action<AnsiWriter> action) => _inner.WriteAnsi(action);
}
