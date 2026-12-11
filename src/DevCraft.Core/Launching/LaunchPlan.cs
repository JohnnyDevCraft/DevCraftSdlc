namespace DevCraft.Core.Launching;

/// <summary>What <c>POST /api/launch</c> will start, or the refusal: <see cref="NotFound"/> for an unknown Feature or Repo, otherwise a conflict with the reason.</summary>
public sealed record LaunchPlan(DetachedLaunch? Launch, string Message, bool NotFound = false)
{
    public static LaunchPlan Refuse(string message) => new(null, message);
}
