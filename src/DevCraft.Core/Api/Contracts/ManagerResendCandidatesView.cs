namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// Answer of <c>GET /api/manager/resend-candidates</c> (WI-151 TASK-056): acknowledged records Manager lacks. When
/// <see cref="Available"/> is false, <see cref="Reason"/> says why and the list is empty.
/// </summary>
public sealed record ManagerResendCandidatesView(bool Available, string? Reason, IReadOnlyList<ManagerSyncRecordRefView> Candidates);
