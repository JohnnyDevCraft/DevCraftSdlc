namespace DevCraft.Core.Workflow;

/// <summary>What happens next for a Feature, as the scheduler's rules see it (WI-140 R4.1).</summary>
public enum NextActionKind
{
    /// <summary>The loop starts the stage's agent when an agent slot and the working copy allow it.</summary>
    WillStart,

    /// <summary>The stage waits for the operator's Run (automation None, or Gated with a gated agent).</summary>
    AwaitingRun,

    /// <summary>A run of the Feature is open.</summary>
    Running,

    /// <summary>No agent is configured for the stage.</summary>
    NoAgent,

    /// <summary>The Feature has no working copy.</summary>
    NoCopy,

    /// <summary>The working copy is quarantined, so no automatic run starts.</summary>
    Quarantined,

    /// <summary>Implementation finished; DevCraft creates the pull request.</summary>
    PullRequestPending,

    /// <summary>The pull request waits for review and approval; never a step gate.</summary>
    AwaitingApproval,

    /// <summary>Blocked: a resolver agent may try to answer the block.</summary>
    ResolverMayStart,

    /// <summary>Blocked: a resolver already tried this block, so it waits for the operator.</summary>
    ResolverAlreadyTried,

    /// <summary>Blocked: the automatic resolution limit is reached.</summary>
    ResolverLimitReached,

    /// <summary>The Feature is Complete or Canceled.</summary>
    Closed,
}
