using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/manager/held/retry</c> (WI-151 TASK-057): <see cref="Scope"/> Record needs the entity type and source
/// ID, Project needs the Project ID, All needs nothing.
/// </summary>
public sealed record ManagerHeldRetryRequest(
    ManagerHoldRetryScope Scope,
    ManagerSyncEntityType? EntityType = null,
    Guid? SourceId = null,
    Guid? ProjectId = null);
