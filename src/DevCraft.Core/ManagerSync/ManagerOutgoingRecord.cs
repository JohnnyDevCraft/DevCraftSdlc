using System.Text.Json.Nodes;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// One record ready to send: the revision it carries, whether it is a tombstone, and its allowlisted DTO as JSON
/// (<see cref="Data"/> is null for a tombstone). <see cref="Name"/> is the record's display name for held reasons (R22).
/// </summary>
public sealed record ManagerOutgoingRecord(ManagerSyncRef Ref, long Revision, bool Deleted, DateTime? DeletedAt, JsonObject? Data, string? Name);
