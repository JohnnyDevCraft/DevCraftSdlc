using DevCraft.Cli.Board;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Fake git, shell, interactive launcher and directory opener behind <see cref="FeatureTools"/>.</summary>
internal sealed class FeatureToolsForTests
{
    private FeatureToolsForTests(Func<string, string, ShellResult>? shell)
    {
        Shell = new FakeShellRunner(shell ?? ((_, _) => new ShellResult(0, "{}", "")));
        Tools = new FeatureTools(Git, Shell, Interactive, Opener);
    }

    public RecordingGitRunner Git { get; } = new();

    public FakeShellRunner Shell { get; }

    public FakeInteractiveProcessRunner Interactive { get; } = new();

    public RecordingDirectoryOpener Opener { get; } = new();

    public FeatureTools Tools { get; }

    public static FeatureToolsForTests Create(Func<string, string, ShellResult>? shell = null) => new(shell);

    internal sealed class RecordingDirectoryOpener : IFeatureDirectoryOpener
    {
        public List<string> Opened { get; } = [];

        public bool Open(string directory)
        {
            Opened.Add(directory);
            return true;
        }
    }
}
