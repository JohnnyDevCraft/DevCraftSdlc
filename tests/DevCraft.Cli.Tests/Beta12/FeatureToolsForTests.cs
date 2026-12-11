using DevCraft.Cli.Board;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Fake git, shell and interactive launcher behind <see cref="FeatureTools"/>.</summary>
internal sealed class FeatureToolsForTests
{
    private FeatureToolsForTests(Func<string, string, ShellResult>? shell)
    {
        Shell = new FakeShellRunner(shell ?? ((_, _) => new ShellResult(0, "{}", "")));
        Tools = new FeatureTools(Git, Shell, Interactive);
    }

    public RecordingGitRunner Git { get; } = new();

    public FakeShellRunner Shell { get; }

    public FakeInteractiveProcessRunner Interactive { get; } = new();

    public FeatureTools Tools { get; }

    public static FeatureToolsForTests Create(Func<string, string, ShellResult>? shell = null) => new(shell);
}
