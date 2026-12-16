namespace DevCraft.Core.Git;

/// <summary>
/// A working copy's effective <c>origin</c> as <c>git remote get-url origin</c> reports it (WI-151 R2). "No origin" and "could
/// not read" are different answers: only the first means the repository is local-only. <see cref="Reason"/> is a short fixed
/// text, never Git's own output, so no URL or credential ends up in it.
/// </summary>
public sealed record OriginResult(OriginResultKind Kind, string? Url, string? Reason)
{
    public static OriginResult NoOrigin { get; } = new(OriginResultKind.NoOrigin, null, null);

    public static OriginResult Found(string url) => new(OriginResultKind.Found, url, null);

    public static OriginResult Unavailable(string reason) => new(OriginResultKind.Unavailable, null, reason);
}
