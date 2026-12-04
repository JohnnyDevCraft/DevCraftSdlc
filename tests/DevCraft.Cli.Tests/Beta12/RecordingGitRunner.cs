namespace DevCraft.Cli.Tests.Beta12;

/// <summary>A scripted git runner that also records the working directory of every call.</summary>
public sealed class RecordingGitRunner : IGitRunner
{
    public FakeGitRunner Inner { get; } = new();

    public List<(string WorkingDirectory, string Arguments)> Calls { get; } = [];

    /// <summary>When set, every call throws it, as <c>ProcessGitRunner</c> does when git is not installed.</summary>
    public Exception? Throws { get; set; }

    public RecordingGitRunner On(string arguments, int exitCode = 0, string output = "", string error = "")
    {
        Inner.On(arguments, exitCode, output, error);
        return this;
    }

    public TerminalProcessResult Run(string workingDirectory, IReadOnlyList<string> arguments)
    {
        Calls.Add((workingDirectory, string.Join(' ', arguments)));
        if (Throws is not null)
        {
            throw Throws;
        }

        return Inner.Run(workingDirectory, arguments);
    }
}
