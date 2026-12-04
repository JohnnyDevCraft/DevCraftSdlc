namespace DevCraft.Core.Api.Contracts;

/// <summary>Why a Work Item waits for a Repo Group, per Project.</summary>
public sealed record WorkItemWaitReason(Guid ProjectId, string ProjectName, string GroupName, string? Path, string Reason, string Message);
