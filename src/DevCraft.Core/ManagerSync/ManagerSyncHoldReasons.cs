namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Reasons for records Manager refused (R22, A11). Each starts with "Manager", so
/// <see cref="ManagerSyncValidator.IsValidatorReason"/> never takes one for its own: the scanner keeps these holds until
/// the record changes instead of clearing them on the next scan.
/// </summary>
public static class ManagerSyncHoldReasons
{
    /// <summary>A record that made Manager fail on 3 consecutive cycles while it was otherwise up (A11).</summary>
    public const string ServerError = "Manager server error on this record (WI-129)";

    /// <summary>
    /// How long a <see cref="ServerError"/> hold is kept before the record is sent again unedited, as a probe. A 5xx can be
    /// fixed on the server without the record changing, so unlike a 422 or 413 this hold must not last until the record is
    /// edited. The record stays held while it is probed: <see cref="ManagerOutbox"/> sends it alone after the rest of its
    /// type, a <c>Processed</c> answer releases it, and a 5xx on a healthy cycle holds it again for another window (PR #8
    /// review 3, item 1).
    /// </summary>
    public static readonly TimeSpan ServerErrorRetryAfter = TimeSpan.FromHours(1);

    /// <summary>True when a record held with <paramref name="reason"/> since <paramref name="heldAt"/> is due to be probed at <paramref name="now"/>.</summary>
    public static bool IsProbeDue(string? reason, DateTime heldAt, DateTime now) =>
        reason == ServerError && now - heldAt >= ServerErrorRetryAfter;

    private const int MessageLimit = 500;

    /// <summary>A 422 for this record alone, with Manager's message.</summary>
    public static string Rejected(ManagerOutgoingRecord record, string message)
    {
        var text = message.Length > MessageLimit ? message[..MessageLimit] + "..." : message;
        return $"Manager rejected this {Describe(record)}: {text}";
    }

    /// <summary>A 413 for this record alone.</summary>
    public static string TooLarge(ManagerOutgoingRecord record) => $"Manager refused this {Describe(record)} as too large (HTTP 413)";

    private static string Describe(ManagerOutgoingRecord record)
    {
        var label = ManagerSyncEntityTypes.Label(record.Ref.EntityType);
        return string.IsNullOrWhiteSpace(record.Name) ? label : $"{label} \"{record.Name}\"";
    }
}
