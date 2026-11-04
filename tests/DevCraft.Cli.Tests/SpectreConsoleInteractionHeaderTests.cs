using DevCraft.Cli;
using Spectre.Console;

namespace DevCraft.Cli.Tests;

[Collection("Console header")]
public sealed class SpectreConsoleInteractionHeaderTests : IDisposable
{
    private readonly IAnsiConsole previousConsole = AnsiConsole.Console;
    private readonly StringWriter output = new();

    public SpectreConsoleInteractionHeaderTests()
    {
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(output),
        });
        console.Profile.Width = 1000;
        AnsiConsole.Console = console;
    }

    [Fact]
    public void ShowMenuShell_DrawsBranchSwitchedSinceLastCommand()
    {
        using HeaderTestRepository repository = new();
        CliHeaderContextCache.Initialize(repository.Path);
        repository.SwitchToNewBranch("topic");

        new SpectreConsoleInteraction().ShowMenuShell();

        Assert.Contains("| topic", output.ToString());
    }

    [Fact]
    public void StartupStage_ReusesCachedBranch()
    {
        using HeaderTestRepository repository = new();
        CliHeaderContextCache.Initialize(repository.Path);
        repository.SwitchToNewBranch("topic");

        new SpectreConsoleInteraction().ShowStartupStage("Checking for code...");

        Assert.Contains("| main", output.ToString());
        Assert.DoesNotContain("| topic", output.ToString());
    }

    public void Dispose()
    {
        AnsiConsole.Console = previousConsole;
        CliHeaderContextCache.Initialize(Environment.CurrentDirectory);
    }
}
