using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// Counts of live records for one entity type or one Project (WI-151 TASK-103, R21): <see cref="Acknowledged"/> Manager has
/// the current revision; <see cref="Pending"/> waits to be sent; <see cref="Held"/> is held; <see cref="Excluded"/> stays on
/// this machine (local-only). A Project row has <see cref="EntityType"/> null; the row for Repo Groups and Work Items, which
/// have no single Project, has <see cref="ProjectId"/> null.
/// </summary>
public sealed record ManagerCompletenessRowView(
    ManagerSyncEntityType? EntityType,
    Guid? ProjectId,
    string? Name,
    int Acknowledged,
    int Pending,
    int Held,
    int Excluded);
