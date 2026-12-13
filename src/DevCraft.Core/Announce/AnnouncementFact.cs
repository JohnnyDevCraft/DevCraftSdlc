namespace DevCraft.Core.Announce;

/// <summary>The committed facts that drive every announcement (WI-140 R5.1, R5.3).</summary>
public enum AnnouncementFact
{
    /// <summary>A Feature or Work Item status changed, or one was created.</summary>
    StatusChange,

    /// <summary>A run's report was accepted (<c>Reported</c> false → true, not Canceled, not Summary).</summary>
    ReportAccepted,

    /// <summary>The resolver budget was exhausted and the escalation recorded.</summary>
    ResolverEscalated,

    /// <summary>The way to a merge newly needs a person (WI-145 R44).</summary>
    MergeNeedsPerson,
}
