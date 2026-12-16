namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The reason code on Manager's per-record 422 (WI-151, <c>SyncRecordRejectedException</c>).</summary>
public enum ManagerRejectionReason
{
    /// <summary><c>missing_parent</c>: a record this one refers to has not reached Manager.</summary>
    MissingParent,

    /// <summary><c>invalid_record</c>: the record's own data failed validation.</summary>
    InvalidRecord,
}
