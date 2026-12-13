using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>Everything needed to start one agent process.</summary>
/// <param name="Title">The window title, for the operator only (never used for ownership).</param>
/// <param name="OperatorPresent">
/// The operator drives this session (AI Assistance, a CLI conversation, attended WorkItem Init), so the opening message may
/// say they are watching. False for every managed Feature run and every unattended run (WI-133 R1.4, R1.5).
/// </param>
/// <param name="FeatureRun">A managed Feature run (step, resolver or review): only these may get the input-wait hooks (WI-133 TASK-037).</param>
public sealed record AgentLaunch(
    Guid RunId,
    AgentSystem System,
    string Model,
    string? ThinkingLevel,
    string WorkingDirectory,
    string PromptFile,
    string LogFile,
    string? Title = null,
    bool OperatorPresent = false,
    bool FeatureRun = false);

/// <summary>
/// Starts tracked agent runs, each in its own interactive terminal window (Spec R1). There is no headless launch: a
/// launch that cannot open a terminal throws, and the run fails with that message.
/// </summary>
public interface IAgentLauncher
{
    /// <summary>
    /// Opens the run's terminal and waits for its supervisor script to record itself. The agent does not start until
    /// <see cref="ISessionControl.Release"/>; on any failure the script is aborted and this throws.
    /// </summary>
    SessionIdentity Start(AgentLaunch launch);
}

public interface IGitInspector
{
    bool Exists(string path);

    /// <summary>True when the working copy has uncommitted changes (RG-14).</summary>
    bool IsDirty(string path);

    void Clone(string remote, string path);

    /// <summary>The checked-out branch, or null when it cannot be read (detached HEAD, not a repository).</summary>
    string? CurrentBranch(string path);

    /// <summary>The repository's default branch (<c>origin/HEAD</c>), else <c>main</c> or <c>master</c>.</summary>
    string DefaultBranch(string path);

    /// <summary>
    /// The only way DevCraft switches a copy to its base branch: checkout plus a verified fast-forward pull, with a
    /// structured result. Never destructive (Spec A, Req 1-4).
    /// </summary>
    GitSyncResult ResetToBase(string path, string baseBranch);

    /// <summary>
    /// Update from remote (Beta 12 R4.6): fetches the current branch's upstream and fast-forwards the current branch with
    /// <c>pull --ff-only</c>, prompts disabled, under the pull timeout. Refuses before any fetch when the copy is missing,
    /// dirty, detached or has no upstream, and after the fetch when it has diverged. Never checks out, resets, cleans,
    /// stashes or forces, and never switches branches.
    /// </summary>
    GitFastForwardResult FastForward(string path);

    /// <summary>The commit HEAD is at, or null when it cannot be read.</summary>
    string? HeadCommit(string path);

    /// <summary>
    /// Puts a clean copy on <paramref name="branch"/> at exactly <paramref name="commit"/> for a review (WI-145 R12): fetches
    /// <c>origin</c>, switches to the branch and fast-forwards it, prompts disabled, under the pull timeout. Refuses a dirty
    /// copy and any other resulting commit. Never resets, cleans, stashes or forces.
    /// </summary>
    GitPrepareResult PrepareBranch(string path, string branch, string commit);

    /// <summary>Live branch, upstream, ahead/behind and dirty count, read without taking locks.</summary>
    GitStatusSummary Status(string path);

    /// <summary>Commits on HEAD that are on no remote.</summary>
    int UnpushedCount(string path);

    /// <summary>True when the repository has at least one remote.</summary>
    bool HasRemote(string path);

    /// <summary>
    /// The remotes in three states: some, none (local-only), or unreadable (WI-143 R6.1, PR #16 review S2). Use this, not
    /// <see cref="HasRemote"/>, wherever "no remote" changes what DevCraft pushes or reports.
    /// </summary>
    Git.RemotesResult Remotes(string path);

    /// <summary><c>git add -A</c> (AFC-10c).</summary>
    GitResult AddAll(string path);

    /// <summary>True when the index has staged changes.</summary>
    bool HasStagedChanges(string path);

    GitResult Commit(string path, string message);

    /// <summary><c>git push -u origin {branch}</c>.</summary>
    GitResult PushWithUpstream(string path, string branch);
}

public sealed record GitResult(bool Ok, string Output);

public sealed record ShellResult(int ExitCode, string Output, string Error);

/// <summary>Runs a command line in the operator's shell with the profile loaded.</summary>
public interface IShellRunner
{
    Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs a command and writes its output to <paramref name="logFile"/> as it arrives, so it is kept when the command is
    /// canceled (WI-145 A8). Returns the exit code when the command itself ends, even if a process it left running still
    /// holds the output open.
    /// </summary>
    async Task<int> RunLoggedAsync(string commandLine, string workingDirectory, string logFile, CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(commandLine, workingDirectory, cancellationToken);
        await File.WriteAllTextAsync(logFile, result.Output + result.Error, CancellationToken.None);
        return result.ExitCode;
    }

    /// <summary>Quotes one value for this shell.</summary>
    string Quote(string value);
}
