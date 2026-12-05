using DevCraft.Core.Data;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Operations;

/// <summary>
/// How a shared operation runs (WI-128 TASK-034, A6): who it is for, an optional step that commits with its effect, and
/// whether it serializes with the automation engine.
/// </summary>
public sealed record OperationContext(LogAuthor Author)
{
    /// <summary>The local API: the operator, no hook, and today's locking.</summary>
    public static OperationContext Operator { get; } = new(LogAuthor.Operator);

    /// <summary>
    /// Runs inside the operation's single database transaction, after a successful effect and just before it commits; a
    /// throw rolls the effect back with it (R30). Not called when the operation fails or asks for confirmation.
    /// </summary>
    public Func<DevCraftDbContext, CancellationToken, Task>? BeforeCommit { get; init; }

    /// <summary>
    /// When true, operations that do not lock today take the engine lock once around their database phase. Move and
    /// Complete always lock as they do today. Callers must not hold the lock themselves: it is not re-entrant (A6).
    /// </summary>
    public bool SerializeWithEngine { get; init; }
}
