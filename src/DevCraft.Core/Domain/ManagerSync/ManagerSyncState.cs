namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>
/// What the service has learned while talking to Manager: one row. Everything here belongs to <see cref="Origin"/> and is
/// cleared when the effective origin changes (R3). Tokens are never stored here (D2).
/// </summary>
public class ManagerSyncState
{
    public const int SingletonId = 1;

    /// <summary>The longest <see cref="TokenUrl"/> kept; a longer one is not stored and the grant uses discovery.</summary>
    public const int TokenUrlMaxLength = 2048;

    public int Id { get; set; } = SingletonId;

    /// <summary>The origin the rest of this row belongs to.</summary>
    public string? Origin { get; set; }

    /// <summary>The source epoch sent on sync sessions; a new one is started after a restore (D6, R16).</summary>
    public Guid? Epoch { get; set; }

    /// <summary>The last revision handed out; revisions only increase within an epoch (D5, R20).</summary>
    public long RevisionCounter { get; set; }

    public ManagerSyncConnectionStatus ConnectionStatus { get; set; } = ManagerSyncConnectionStatus.NotConnected;

    public DateTime? LastPushAt { get; set; }

    public DateTime? LastPullAt { get; set; }

    public DateTime? NextAttemptAt { get; set; }

    /// <summary>The last failure, already redacted, in plain words.</summary>
    public string? LastError { get; set; }

    public DateTime? LastErrorAt { get; set; }

    /// <summary>How many consecutive failures the retry delay is based on; 0 after a good cycle.</summary>
    public int BackoffLevel { get; set; }

    /// <summary>The public client ID from the discovery document of <see cref="Origin"/>.</summary>
    public string? DiscoveredClientId { get; set; }

    /// <summary>
    /// The validated token URL of <see cref="Origin"/>, stored at Connect so a refresh after a restart needs no discovery
    /// call (review N4, A5). Null for a connection made before it was stored; the grant then falls back to discovery.
    /// </summary>
    public string? TokenUrl { get; set; }

    /// <summary>The capability list from the discovery document, as a JSON array (D4, D12-B).</summary>
    public string? Capabilities { get; set; }

    public string? ProtocolVersion { get; set; }

    /// <summary>When the discovery document was last read for capabilities (A5).</summary>
    public DateTime? LastCapabilityCheckAt { get; set; }

    /// <summary>Why the last capability refresh was not applied, shown in status (A5).</summary>
    public string? CapabilityWarning { get; set; }

    /// <summary>Manager's clock minus the local clock at the last heartbeat, in milliseconds (A9). Null before any heartbeat.</summary>
    public long? ClockOffsetMilliseconds { get; set; }

    /// <summary>Manager's per-type cursors (<c>last_applied_revision</c>), as a JSON object keyed by entity type.</summary>
    public string? Cursors { get; set; }

    /// <summary>Directives waiting on Manager, from the last heartbeat.</summary>
    public int PendingDirectiveCount { get; set; }

    /// <summary>Manager's <c>remote_directives_enabled</c> flag for this installation, from the last read (R26).</summary>
    public bool ServerDirectivesEnabled { get; set; }

    /// <summary>How the last cycle ended for completeness: Partial when records stayed held or unprocessed (WI-151 R21).</summary>
    public ManagerCycleOutcome LastCycleOutcome { get; set; }

    public DateTime? LastCycleAt { get; set; }

    /// <summary>A short, redacted reason for a Partial or Failed cycle.</summary>
    public string? LastCycleReason { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
