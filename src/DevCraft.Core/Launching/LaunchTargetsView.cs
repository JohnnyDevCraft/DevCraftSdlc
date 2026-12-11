namespace DevCraft.Core.Launching;

/// <summary>
/// <c>GET /api/features/{id}/launch-targets</c> (WI-143 TASK-022, A3): the single source both clients use for the launch
/// buttons, their enabled state and the multi-repo chooser.
/// </summary>
public sealed record LaunchTargetsView(Guid FeatureId, IReadOnlyList<LaunchCopy> Copies, LaunchAvailability VsCode, LaunchAvailability Terminal);
