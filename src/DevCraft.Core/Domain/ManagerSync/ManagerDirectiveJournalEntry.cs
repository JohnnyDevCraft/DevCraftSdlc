namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>
/// One remote directive as handled on this machine, so it runs at most once and its result is reported even after a
/// restart (Research T8, R31, A7). Unique per <see cref="Origin"/> and <see cref="DirectiveId"/> (A8).
/// </summary>
public class ManagerDirectiveJournalEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Manager's directive id.</summary>
    public string DirectiveId { get; set; } = "";

    /// <summary>The origin the directive came from; flush and resume only touch the current origin (A8).</summary>
    public string Origin { get; set; } = "";

    /// <summary>The directive type as Manager sent it, for example <c>RunFeature</c>.</summary>
    public string Type { get; set; } = "";

    /// <summary><c>WorkItem</c> or <c>Feature</c>; null when the directive names no target.</summary>
    public string? TargetType { get; set; }

    public Guid? TargetId { get; set; }

    /// <summary>The directive's parameters as received (instructions, target and expected status, expected revision), as JSON.</summary>
    public string? Parameters { get; set; }

    public ManagerDirectiveState State { get; set; } = ManagerDirectiveState.Received;

    public ManagerDirectiveOutcome? Outcome { get; set; }

    /// <summary>The message sent with the final event.</summary>
    public string? Message { get; set; }

    /// <summary>The <c>source_event_id</c> of the InProgress event; generated once so a retry sends the same id.</summary>
    public Guid InProgressEventId { get; set; } = Guid.NewGuid();

    /// <summary>The <c>source_event_id</c> of the final event; generated once so a retry sends the same id.</summary>
    public Guid FinalEventId { get; set; } = Guid.NewGuid();

    /// <summary>Manager's <c>created_at</c>, in Manager's clock (A9).</summary>
    public DateTime? ServerCreatedAt { get; set; }

    /// <summary>Manager's <c>expires_at</c>, in Manager's clock (A9).</summary>
    public DateTime? ServerExpiresAt { get; set; }

    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;

    public DateTime? AcknowledgedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? AppliedAt { get; set; }

    public DateTime? ReportedAt { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
