namespace DevCraft.Core.Launching;

/// <summary>
/// What <c>POST /api/launch</c> will start, or the refusal: <see cref="NotFound"/> for an unknown Feature or Repo,
/// <see cref="Invalid"/> for a request that could never succeed (a bad target, no id, a copy not offered), otherwise a
/// conflict with the reason.
/// </summary>
public sealed record LaunchPlan(DetachedLaunch? Launch, string Message, bool NotFound = false, bool Invalid = false)
{
    public static LaunchPlan Refuse(string message) => new(null, message);

    public static LaunchPlan BadRequest(string message) => new(null, message, Invalid: true);
}
