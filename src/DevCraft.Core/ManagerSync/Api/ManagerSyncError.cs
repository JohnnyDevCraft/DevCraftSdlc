namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// A classified Manager failure. <see cref="Message"/> is safe to show: it is Manager's own 4xx message text or a fixed
/// sentence, never exception text, a 5xx body or anything from a token call.
/// </summary>
public sealed record ManagerSyncError(
    ManagerSyncErrorKind Kind,
    int? HttpStatus,
    string Message,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? ValidationErrors = null);
