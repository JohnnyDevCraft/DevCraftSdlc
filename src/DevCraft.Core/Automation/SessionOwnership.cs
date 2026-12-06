namespace DevCraft.Core.Automation;

/// <summary>
/// The one ownership rule every Unix stop path uses (Spec R5.2, Analysis A7). A process belongs to a run only when it is
/// in the run's terminal session, runs as the service's user, is not an ancestor of the run's script, and either the
/// script leads its own session and is verified by PID and start time, or the process carries the run's token
/// (<c>DEVCRAFT_RUN_ID</c>), or it is the verified script itself. A terminal program, the login shell around a macOS
/// <c>.command</c> script, another run and any process that reused a PID never pass.
/// </summary>
public static class SessionOwnership
{
    /// <summary>How far a recorded start time may be from the live process's (clock-tick and <c>ps</c> rounding).</summary>
    public static readonly TimeSpan StartTimeTolerance = TimeSpan.FromSeconds(1);

    /// <summary>The script leader, when the live process at its PID is the one the identity recorded; otherwise null.</summary>
    public static ProcessEntry? VerifiedLeader(SessionIdentity identity, IProcessTable table)
    {
        if (identity.LeaderStartedAt is not DateTime recorded || table.Get(identity.LeaderPid) is not { } live)
        {
            return null;
        }

        if ((live.StartedAt - recorded).Duration() > StartTimeTolerance)
        {
            return null;
        }

        return identity.SessionId is int session && live.SessionId != session ? null : live;
    }

    /// <summary>Every live process the run owns, the verified leader included.</summary>
    public static IReadOnlyList<ProcessEntry> Owned(SessionIdentity identity, IProcessTable table)
    {
        if (identity.SessionId is null)
        {
            return [];
        }

        var processes = table.List();
        var leader = VerifiedLeader(identity, table);
        var ancestors = Ancestors(leader, processes);
        return processes.Where(p => Owns(identity, p, leader, ancestors, table)).ToList();
    }

    /// <summary>The ownership test for one process; <paramref name="leader"/> is <see cref="VerifiedLeader"/>'s result.</summary>
    public static bool Owns(SessionIdentity identity, ProcessEntry process, ProcessEntry? leader, IReadOnlySet<int> leaderAncestors, IProcessTable table)
    {
        if (identity.SessionId is not int session || process.SessionId != session || process.Uid != table.CurrentUid
            || leaderAncestors.Contains(process.Pid))
        {
            return false;
        }

        if (leader is not null && process.Pid == leader.Pid)
        {
            return true;
        }

        if (leader is not null && session == identity.LeaderPid)
        {
            return true;
        }

        return string.Equals(table.RunIdOf(process.Pid), identity.RunId.ToString(), StringComparison.OrdinalIgnoreCase)
               || string.Equals(table.RunIdOf(process.Pid), identity.RunId.ToString("N"), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The PIDs above the leader in the process tree; none of them is ever owned.</summary>
    public static IReadOnlySet<int> Ancestors(ProcessEntry? leader, IReadOnlyList<ProcessEntry> processes)
    {
        var result = new HashSet<int>();
        if (leader is null)
        {
            return result;
        }

        var byPid = processes.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
        var parent = leader.ParentPid;
        while (parent > 0 && result.Add(parent) && byPid.TryGetValue(parent, out var next))
        {
            parent = next.ParentPid;
        }

        return result;
    }
}
