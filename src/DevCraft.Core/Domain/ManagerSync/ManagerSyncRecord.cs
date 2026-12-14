namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>
/// The last state of one local record as projected for Manager: its DTO hash, the revision it was given and the revision
/// Manager acknowledged (D5, R19, R20). Unique per <see cref="EntityType"/> and <see cref="SourceId"/>.
/// </summary>
public class ManagerSyncRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public ManagerSyncEntityType EntityType { get; set; }

    /// <summary>The local record's id, sent as <c>source_id</c>.</summary>
    public Guid SourceId { get; set; }

    /// <summary>Lowercase hex SHA-256 of the allowlisted DTO.</summary>
    public string DtoHash { get; set; } = "";

    public long Revision { get; set; }

    /// <summary>The revision Manager processed; null when it has processed none. Up to date when equal to <see cref="Revision"/>.</summary>
    public long? AcknowledgedRevision { get; set; }

    /// <summary>The local record is gone; the next push sends a tombstone.</summary>
    public bool Deleted { get; set; }

    public DateTime? DeletedAt { get; set; }

    /// <summary>Why the record is not sent (R22, R25a); null when it can be sent.</summary>
    public string? HeldReason { get; set; }

    /// <summary>What kind of hold <see cref="HeldReason"/> is (WI-151 R9); <see cref="ManagerHoldKind.None"/> when not held.</summary>
    public ManagerHoldKind HoldKind { get; set; }

    /// <summary>For a dependency hold: the parent Manager said it lacks.</summary>
    public ManagerSyncEntityType? HeldParentType { get; set; }

    public Guid? HeldParentSourceId { get; set; }

    /// <summary>Automatic retries of this hold so far; capped (WI-151 R9).</summary>
    public int HoldAttempts { get; set; }

    /// <summary>The earliest time an automatic retry may send the record again.</summary>
    public DateTime? NextAttemptAt { get; set; }

    /// <summary>
    /// The record belongs to a local-only Project that is not opted in, or a Work Item linked only to such Projects (WI-151
    /// R16, R17). It is never sent, never tombstoned and its hash and revision stay frozen until it is eligible again.
    /// </summary>
    public bool Excluded { get; set; }

    /// <summary>
    /// The local-only Project that excludes this record. A record deleted while excluded sends its tombstone only once this
    /// Project is eligible again (WI-151 AN-03).
    /// </summary>
    public Guid? ExcludedBy { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
