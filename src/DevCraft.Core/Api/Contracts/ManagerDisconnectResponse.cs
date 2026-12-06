namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// The answer to <c>DELETE /api/manager/connection</c>. The local sign-in is always removed (R14);
/// <see cref="ManagerNotified"/> says whether Manager was told, and <see cref="Warning"/> says why not.
/// </summary>
public sealed record ManagerDisconnectResponse(bool Ok, bool ManagerNotified, string? Warning);
