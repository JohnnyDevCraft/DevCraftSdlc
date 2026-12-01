using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

internal sealed class FakeAgentLauncher : IAgentLauncher
{
    private int _nextPid = 1000;

    public List<AgentLaunch> Launches { get; } = [];
    public HashSet<int> Alive { get; } = [];
    public List<int> Stopped { get; } = [];

    public int Start(AgentLaunch launch)
    {
        Launches.Add(launch);
        var pid = _nextPid++;
        Alive.Add(pid);
        return pid;
    }

    public bool IsAlive(int processId) => Alive.Contains(processId);

    public void Stop(int processId)
    {
        Stopped.Add(processId);
        Alive.Remove(processId);
    }

    public void ExitAll() => Alive.Clear();
}

internal sealed class FakeGitInspector : IGitInspector
{
    public HashSet<string> Dirty { get; } = new(StringComparer.Ordinal);
    public List<(string Remote, string Path)> Clones { get; } = [];
    public Dictionary<string, string> Branches { get; } = new(StringComparer.Ordinal);
    public List<(string Path, string Branch)> Checkouts { get; } = [];
    public string Default { get; set; } = "main";

    public HashSet<string> Missing { get; } = new(StringComparer.Ordinal);
    public bool FailClones { get; set; }

    public bool Exists(string path) => !Missing.Contains(path);

    public bool IsDirty(string path) => Dirty.Contains(path);

    public void Clone(string remote, string path)
    {
        if (FailClones)
        {
            throw new InvalidOperationException($"No remote repository URL to clone into {path}.");
        }

        Clones.Add((remote, path));
        Missing.Remove(path);
    }

    public string? CurrentBranch(string path) => Branches.TryGetValue(path, out var branch) ? branch : Default;

    public string DefaultBranch(string path) => Default;

    public bool Checkout(string path, string branch)
    {
        Checkouts.Add((path, branch));
        Branches[path] = branch;
        return true;
    }
}

internal sealed class FakeShellRunner : IShellRunner
{
    private readonly Queue<ShellResult> _results = new();

    public List<(string Command, string WorkingDirectory)> Calls { get; } = [];

    public void Enqueue(int exitCode, string output, string error = "") => _results.Enqueue(new ShellResult(exitCode, output, error));

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        Calls.Add((commandLine, workingDirectory));
        return Task.FromResult(_results.Count > 0 ? _results.Dequeue() : new ShellResult(0, "", ""));
    }

    public string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
