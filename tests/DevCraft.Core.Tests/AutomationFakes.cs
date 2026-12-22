using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>
/// The agent launcher and the session control in one fake, because a session is what the launcher started. Each launch
/// gets a PID, a start time and a session id; <see cref="Alive"/> holds the PIDs whose agent is still running.
/// </summary>
internal sealed class FakeAgentLauncher : IAgentLauncher, ISessionControl
{
    private int _nextPid = 1000;

    public static readonly DateTime StartTime = new(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc);

    public List<AgentLaunch> Launches { get; } = [];
    public List<SessionIdentity> Identities { get; } = [];
    public HashSet<int> Alive { get; } = [];

    /// <summary>PIDs that got a graceful stop request (the old name, kept so older tests read the same).</summary>
    public List<int> Stopped { get; } = [];

    /// <summary>Every session call in order, with the identity it named.</summary>
    public List<(string Call, SessionIdentity Identity)> Calls { get; } = [];

    /// <summary>PIDs whose agent ignores a graceful stop; only a forced stop ends them.</summary>
    public HashSet<int> IgnoreStop { get; } = [];

    /// <summary>PIDs whose agent exited and wrote its exit marker (the script may still be at its review prompt).</summary>
    public HashSet<int> Exited { get; } = [];

    /// <summary>Straggler members per PID, for the unexpected-exit sweep.</summary>
    public Dictionary<int, List<int>> Stragglers { get; } = [];

    /// <summary>Legacy (pre-beta.13) PIDs whose process still runs that run's own script.</summary>
    public Dictionary<int, Guid> LegacyScripts { get; } = [];

    /// <summary>When set and it returns an exception for a launch, Start throws it and records nothing.</summary>
    public Func<AgentLaunch, Exception?>? Fail { get; set; }

    /// <summary>When set, Release throws it (the script could not be released).</summary>
    public Exception? FailRelease { get; set; }

    /// <summary>The terminal id a launch reports, and the preferred one it fell back from.</summary>
    public string TerminalId { get; set; } = "gnome-terminal";
    public string? FellBackFrom { get; set; }

    /// <summary>Runs when a session is released, so a test can observe the order of persist and release.</summary>
    public Action<SessionIdentity>? OnRelease { get; set; }

    /// <summary>Runs when a process is stopped, for tests where the stopped agent leaves something behind.</summary>
    public Action<int>? OnStop { get; set; }

    public SessionIdentity Start(AgentLaunch launch)
    {
        if (Fail?.Invoke(launch) is { } failure)
        {
            throw failure;
        }

        Launches.Add(launch);
        var pid = _nextPid++;
        Alive.Add(pid);
        var identity = new SessionIdentity(launch.RunId, pid, StartTime.AddSeconds(pid), pid, TerminalId, null, FellBackFrom);
        Identities.Add(identity);
        return identity;
    }

    public void Release(SessionIdentity identity)
    {
        Calls.Add(("Release", identity));
        OnRelease?.Invoke(identity);
        if (FailRelease is not null)
        {
            throw FailRelease;
        }
    }

    public void Abort(SessionIdentity identity)
    {
        Calls.Add(("Abort", identity));
        Alive.Remove(identity.LeaderPid);
    }

    /// <summary>Runs inside every liveness check, for tests that act between the engine's query and its decision.</summary>
    public Action<SessionIdentity>? OnIsAlive { get; set; }

    public bool IsAlive(SessionIdentity identity)
    {
        OnIsAlive?.Invoke(identity);
        return Alive.Contains(identity.LeaderPid) && !Exited.Contains(identity.LeaderPid);
    }

    public bool LeaderAlive(SessionIdentity identity) => Alive.Contains(identity.LeaderPid);

    public bool ExitRecorded(SessionIdentity identity) => Exited.Contains(identity.LeaderPid);

    public IReadOnlyList<int> Members(SessionIdentity identity) => Stragglers.GetValueOrDefault(identity.LeaderPid) ?? [];

    /// <summary>Runs whose Claude Code hooks wrote a wait marker (WI-133 TASK-036).</summary>
    public HashSet<Guid> Waiting { get; } = [];

    /// <summary>The last message the Stop hook recorded, per run.</summary>
    public Dictionary<Guid, string> LastMessages { get; } = [];

    /// <summary>The wait marker's write time per run; a run in <see cref="Waiting"/> without one reports a fixed time.</summary>
    public Dictionary<Guid, DateTime> WaitTimes { get; } = [];

    public DateTime? WaitRecordedAt(SessionIdentity identity) =>
        Waiting.Contains(identity.RunId) ? WaitTimes.GetValueOrDefault(identity.RunId) : null;

    public string? LastMessage(SessionIdentity identity) => LastMessages.GetValueOrDefault(identity.RunId);

    /// <summary>Runs whose wait markers were removed; kept out of <see cref="Calls"/>, which tests compare in order.</summary>
    public List<Guid> WaitCleared { get; } = [];

    public void ClearWaitMarkers(SessionIdentity identity)
    {
        WaitCleared.Add(identity.RunId);
        Waiting.Remove(identity.RunId);
        LastMessages.Remove(identity.RunId);
    }

    public void RequestStop(SessionIdentity identity)
    {
        Calls.Add(("RequestStop", identity));
        OnStop?.Invoke(identity.LeaderPid);
        Stopped.Add(identity.LeaderPid);
        if (!IgnoreStop.Contains(identity.LeaderPid))
        {
            Alive.Remove(identity.LeaderPid);
        }
    }

    /// <summary>Runs inside ForceStop and CloseWindow (outside the fake's lock), for tests that check they run in parallel.</summary>
    public Action<SessionIdentity>? OnForceStop { get; set; }
    public Action<SessionIdentity>? OnCloseWindow { get; set; }

    // The engine forces sessions and closes their windows in parallel; these two calls take the lock.
    private readonly object _gate = new();

    public void ForceStop(SessionIdentity identity)
    {
        OnForceStop?.Invoke(identity);
        lock (_gate)
        {
            Calls.Add(("ForceStop", identity));
            Alive.Remove(identity.LeaderPid);
            Stragglers.Remove(identity.LeaderPid);
        }
    }

    public void StopMembers(SessionIdentity identity)
    {
        Calls.Add(("StopMembers", identity));
        Stragglers.Remove(identity.LeaderPid);
    }

    public void StopLeader(SessionIdentity identity)
    {
        Calls.Add(("StopLeader", identity));
        Alive.Remove(identity.LeaderPid);
    }

    public void CloseWindow(SessionIdentity identity)
    {
        OnCloseWindow?.Invoke(identity);
        lock (_gate)
        {
            Calls.Add(("CloseWindow", identity));
        }
    }

    public bool IsLegacyScriptAlive(Guid runId, int processId) =>
        LegacyScripts.TryGetValue(processId, out var owner) && owner == runId && Alive.Contains(processId);

    /// <summary>The calls of one kind, in order.</summary>
    public List<SessionIdentity> CallsOf(string call) => Calls.Where(c => c.Call == call).Select(c => c.Identity).ToList();

    /// <summary>Every agent exits on its own (the window closes with it).</summary>
    public void ExitAll() => Alive.Clear();
}

/// <summary>
/// A process table held in memory: processes with parent, session, start time, uid, token and command line. Signals are
/// recorded; SIGKILL always ends a process, SIGTERM ends it unless it is in <see cref="IgnoreTerm"/>.
/// </summary>
internal sealed class FakeProcessTable : IProcessTable
{
    public int CurrentUid { get; set; } = 1000;
    public Dictionary<int, ProcessEntry> Processes { get; } = [];
    public Dictionary<int, string> Tokens { get; } = [];
    public Dictionary<int, string> CommandLines { get; } = [];
    public List<(int Pid, int Signal)> Signals { get; } = [];
    public HashSet<int> IgnoreTerm { get; } = [];

    /// <summary>PIDs whose signals the system refuses (EPERM).</summary>
    public HashSet<int> Refuse { get; } = [];

    public ProcessEntry Add(int pid, int parent, int? session, DateTime started, int? uid = null, string? token = null)
    {
        var entry = new ProcessEntry(pid, parent, started, session, uid ?? CurrentUid);
        Processes[pid] = entry;
        if (token is not null)
        {
            Tokens[pid] = token;
        }

        return entry;
    }

    public IReadOnlyList<ProcessEntry> List() => ListFails ? [] : Processes.Values.ToList();

    public ProcessEntry? Get(int pid) => Processes.GetValueOrDefault(pid);

    public string? RunIdOf(int pid) => Tokens.GetValueOrDefault(pid);

    public string? CommandLine(int pid) => CommandLines.GetValueOrDefault(pid);

    /// <summary>PIDs that survive even a forced end.</summary>
    public HashSet<int> IgnoreKill { get; } = [];

    /// <summary>When set, <see cref="List"/> returns nothing, as when <c>ps</c> cannot start.</summary>
    public bool ListFails { get; set; }

    /// <summary>Runs on every read of several argument lists, for example to spend time on the fake clock.</summary>
    public Action? OnArgumentRead { get; set; }

    /// <summary>Executable paths by PID; a missing one is unreadable.</summary>
    public Dictionary<int, string> Paths { get; } = [];

    /// <summary>Arguments by PID, without the program name; a missing one is unreadable.</summary>
    public Dictionary<int, string[]> ArgumentLists { get; } = [];

    /// <summary>Every read of several argument lists.</summary>
    public List<int[]> ArgumentReads { get; } = [];

    public string? ExecutablePath(int pid) => Paths.GetValueOrDefault(pid);

    public IReadOnlyList<string>? Arguments(int pid) => ArgumentLists.GetValueOrDefault(pid);

    public IReadOnlyDictionary<int, IReadOnlyList<string>?> Arguments(IReadOnlyCollection<int> pids)
    {
        ArgumentReads.Add([.. pids]);
        OnArgumentRead?.Invoke();
        return pids.ToDictionary(pid => pid, Arguments);
    }

    public bool Signal(int pid, int signal)
    {
        Signals.Add((pid, signal));
        if (Refuse.Contains(pid) || !Processes.ContainsKey(pid))
        {
            return false;
        }

        if ((signal == UnixSignals.Kill && !IgnoreKill.Contains(pid)) || (signal == UnixSignals.Terminate && !IgnoreTerm.Contains(pid)))
        {
            Processes.Remove(pid);
        }

        return true;
    }

    public List<int> SignalledWith(int signal) => Signals.Where(s => s.Signal == signal).Select(s => s.Pid).ToList();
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

    /// <summary>Runs inside <see cref="IsDirty"/>, which the allocator's availability check calls, so a test can change state mid-check.</summary>
    public Action<string>? OnIsDirty { get; set; }

    public bool IsDirty(string path)
    {
        OnIsDirty?.Invoke(path);
        return Dirty.Contains(path);
    }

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

    /// <summary>The commit each copy stands on; <see cref="PrepareBranch"/> sets it.</summary>
    public Dictionary<string, string> Heads { get; } = new(StringComparer.Ordinal);

    public string? HeadCommit(string path) => Heads.GetValueOrDefault(path);

    public List<(string Path, string Branch, string Commit)> Prepared { get; } = [];

    /// <summary>Copies that cannot be prepared.</summary>
    public HashSet<string> FailPrepare { get; } = new(StringComparer.Ordinal);

    public Action<string>? OnPrepare { get; set; }

    public GitPrepareResult PrepareBranch(string path, string branch, string commit)
    {
        Prepared.Add((path, branch, commit));
        OnPrepare?.Invoke(path);
        if (FailPrepare.Contains(path) || Missing.Contains(path) || Dirty.Contains(path))
        {
            return new GitPrepareResult(false, $"{path}: fake refusal");
        }

        Branches[path] = branch;
        Heads[path] = commit;
        return new GitPrepareResult(true, "");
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

    public bool HasRemote(string path) => !LocalOnly.Contains(path) && !UnreadableRemotes.Contains(path);

    /// <summary>Copies whose <c>git remote</c> fails (PR #16 review S2).</summary>
    public HashSet<string> UnreadableRemotes { get; } = new(StringComparer.Ordinal);

    public Core.Git.RemotesResult Remotes(string path) => UnreadableRemotes.Contains(path)
        ? Core.Git.RemotesResult.Failed($"git remote failed in {path}: fatal: unable to read config")
        : new Core.Git.RemotesResult(true, LocalOnly.Contains(path) ? [] : ["origin"], null);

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
