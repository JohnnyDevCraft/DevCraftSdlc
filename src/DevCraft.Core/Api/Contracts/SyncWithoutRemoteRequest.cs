namespace DevCraft.Core.Api.Contracts;

/// <summary>Body of <c>PUT /api/projects/{id}/sync-without-remote</c> (WI-151 R15).</summary>
public sealed record SyncWithoutRemoteRequest(bool? Enabled);
