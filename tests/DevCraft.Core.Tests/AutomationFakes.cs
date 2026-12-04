using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

internal sealed class FakeAgentLauncher : IAgentLauncher
{
    private int _nextPid = 1000;

    public List<AgentLaunch> Launches { get; } = [];
    public HashSet<int> Alive { get; } = [];
    public List<int> Stopped { get; } = [];

    /// <summary>When set and it returns an exception for a launch, Start throws it and records nothing.</summary>
    public Func<AgentLaunch, Exception?>? Fail { get; set; }

    public int Start(AgentLaunch launch)
    {
        if (Fail?.Invoke(launch) is { } failure)
        {
            throw failure;
        }

        Launches.Add(launch);
        var pid = _nextPid++;
        Alive.Add(pid);
        return pid;
    }

    public bool IsAlive(int processId) => Alive.Contains(processId);

    /// <summary>Runs when a process is stopped, for tests where the stopped agent leaves something behind.</summary>
    public Action<int>? OnStop { get; set; }

    public void Stop(int processId)
    {
        OnStop?.Invoke(processId);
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

    /// <summary>Checkouts done by <see cref="ResetToBase"/>, kept so the older tests read the same.</summary>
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

    public string? CurrentBranch(string path) => Detached.Contains(path) ? null : Branches.TryGetValue(path, out var branch) ? branch : Default;

    public string DefaultBranch(string path) => Default;

    /// <summary>Scripted <see cref="ResetToBase"/> outcomes per path; the default is <see cref="GitSyncOutcome.Ok"/>.</summary>
    public Dictionary<string, GitSyncOutcome> ResetOutcomes { get; } = new(StringComparer.Ordinal);

    /// <summary>Every <see cref="ResetToBase"/> call, in order.</summary>
    public List<(string Path, string Branch)> Resets { get; } = [];

    /// <summary>Runs inside <see cref="ResetToBase"/> before it returns, for tests that need to observe a reset in flight.</summary>
    public Action<string>? OnReset { get; set; }

    public Dictionary<string, int> Unpushed { get; } = new(StringComparer.Ordinal);

    public HashSet<string> LocalOnly { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Detached { get; } = new(StringComparer.Ordinal);

    /// <summary>Paths whose <see cref="Status"/> throws, as a broken repository would.</summary>
    public HashSet<string> BrokenStatus { get; } = new(StringComparer.Ordinal);

    public GitSyncResult ResetToBase(string path, string baseBranch)
    {
        Resets.Add((path, baseBranch));
        OnReset?.Invoke(path);
        var outcome = ResetOutcomes.GetValueOrDefault(path, GitSyncOutcome.Ok);
        if (outcome is not (GitSyncOutcome.Missing or GitSyncOutcome.Dirty or GitSyncOutcome.CheckoutFailed))
        {
            Checkouts.Add((path, baseBranch));
        }

        if (outcome == GitSyncOutcome.Ok)
        {
            Commands.Add((path, "checkout " + baseBranch));
            Branches[path] = baseBranch;
            Detached.Remove(path);
        }
        else if (outcome is GitSyncOutcome.NoUpstream or GitSyncOutcome.Diverged or GitSyncOutcome.PullFailed)
        {
            Commands.Add((path, "checkout " + baseBranch));
            Branches[path] = baseBranch;
        }

        return new GitSyncResult(outcome, CurrentBranch(path), outcome == GitSyncOutcome.Ok ? "" : $"fake {outcome}");
    }

    /// <summary>Every <see cref="FastForward"/> call, in order.</summary>
    public List<string> FastForwards { get; } = [];

    /// <summary>Mirrors the real checks that need no network; otherwise the copy is already up to date.</summary>
    public GitFastForwardResult FastForward(string path)
    {
        FastForwards.Add(path);
        if (Missing.Contains(path))
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Missing, null, "fake Missing");
        }

        if (Dirty.Contains(path))
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Dirty, CurrentBranch(path), "fake Dirty");
        }

        if (Detached.Contains(path))
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Detached, null, "fake Detached");
        }

        return LocalOnly.Contains(path)
            ? new GitFastForwardResult(GitFastForwardOutcome.NoUpstream, CurrentBranch(path), "fake NoUpstream")
            : new GitFastForwardResult(GitFastForwardOutcome.UpToDate, CurrentBranch(path), "Already up to date.");
    }

    public GitStatusSummary Status(string path)
    {
        if (BrokenStatus.Contains(path))
        {
            throw new InvalidOperationException($"git status failed in {path}: fatal: not a git repository");
        }

        var detached = Detached.Contains(path);
        return new GitStatusSummary(detached ? null : CurrentBranch(path), detached, LocalOnly.Contains(path) ? null : "origin/" + CurrentBranch(path),
            UnpushedCount(path), 0, Dirty.Contains(path) ? 1 : 0);
    }

    public int UnpushedCount(string path) => Unpushed.GetValueOrDefault(path);

    public bool HasRemote(string path) => !LocalOnly.Contains(path);

    /// <summary>Changing git commands, in order (add, commit, push, checkout).</summary>
    public List<(string Path, string Command)> Commands { get; } = [];

    /// <summary>A command name (for example "push") that fails.</summary>
    public string? FailCommand { get; set; }

    public GitResult AddAll(string path) => Record(path, "add -A");

    public bool HasStagedChanges(string path) => Dirty.Contains(path);

    public GitResult Commit(string path, string message)
    {
        var result = Record(path, "commit -m " + message);
        if (result.Ok)
        {
            Dirty.Remove(path);
        }

        return result;
    }

    public GitResult PushWithUpstream(string path, string branch) => Record(path, "push -u origin " + branch);

    private GitResult Record(string path, string command)
    {
        Commands.Add((path, command));
        return FailCommand is not null && command.StartsWith(FailCommand, StringComparison.Ordinal)
            ? new GitResult(false, "rejected")
            : new GitResult(true, "");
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

internal sealed class RecordingServiceLog : DevCraft.Core.Logging.IServiceActivityLog
{
    public List<DevCraft.Core.Logging.ServiceLogEntry> Entries { get; } = [];

    public DateTime Now => DateTime.UtcNow;

    public void Write(DevCraft.Core.Logging.ServiceLogEntry entry)
    {
        lock (Entries)
        {
            Entries.Add(entry);
        }
    }

    public DevCraft.Core.Logging.ActivityScope Begin(string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null) =>
        DevCraft.Core.Logging.ActivityScopes.Create(this, category, action, message, relatedIds);
}
