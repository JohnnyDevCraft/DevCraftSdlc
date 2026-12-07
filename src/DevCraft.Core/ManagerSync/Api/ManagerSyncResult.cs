namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// The outcome of one Manager call. <see cref="Succeeded"/> only says the HTTP exchange worked; the body status inside
/// <see cref="Value"/> (batch <c>Processed</c>/<c>Failed</c>, directive <c>Expired</c>, ...) is what the caller must act on.
/// <see cref="HttpStatus"/> tells 201 (created) from 200 (existing) on register and session create.
/// </summary>
public sealed record ManagerSyncResult<T>(T? Value, ManagerSyncError? Error, int? HttpStatus)
{
    public bool Succeeded => Error is null;

    public static ManagerSyncResult<T> Success(T value, int httpStatus) => new(value, null, httpStatus);

    public static ManagerSyncResult<T> Failure(ManagerSyncError error) => new(default, error, error.HttpStatus);
}
