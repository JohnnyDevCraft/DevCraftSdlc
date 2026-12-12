namespace DevCraft.Core.Domain;

/// <summary>What became of DevCraft's merge request for one head (WI-145 R23 to R26). Null means none was made.</summary>
public enum MergeRequestOutcome
{
    /// <summary>The intent was saved and the answer is not known yet; a restart settles it by a read, never by a resend.</summary>
    Requested,
    Queued,
    Merged,

    /// <summary>The request was answered with an error; the same request is not sent again until Run.</summary>
    Refused,

    /// <summary>The service stopped, or the call timed out, before an answer; not sent again until Run.</summary>
    Unknown,
}
