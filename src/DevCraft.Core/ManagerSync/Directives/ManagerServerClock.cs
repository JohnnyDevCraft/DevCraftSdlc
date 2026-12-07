namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>
/// Converts Manager's timestamps to the local clock with the offset measured at this cycle's heartbeat
/// (<c>offset = server_time - local UTC now</c>, A9), so expiry and the error-age rule hold when the clocks differ.
/// </summary>
public readonly record struct ManagerServerClock(TimeSpan Offset)
{
    /// <summary>The local UTC time at which Manager's clock showed <paramref name="serverTime"/>.</summary>
    public DateTime ToLocalUtc(DateTimeOffset serverTime) => serverTime.UtcDateTime - Offset;

    /// <summary>True when <paramref name="expiresAt"/> (Manager time) has passed at <paramref name="localNowUtc"/>.</summary>
    public bool HasExpired(DateTimeOffset? expiresAt, DateTime localNowUtc) =>
        expiresAt is { } at && ToLocalUtc(at) <= localNowUtc;
}
