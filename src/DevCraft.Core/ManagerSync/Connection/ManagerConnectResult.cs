namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The outcome of starting a sign-in: the authorize URL to open, or a plain reason it could not start.</summary>
public sealed record ManagerConnectResult(string? AuthorizeUrl, string? Error)
{
    public bool Ok => Error is null;

    public static ManagerConnectResult Started(string authorizeUrl) => new(authorizeUrl, null);

    public static ManagerConnectResult Refused(string error) => new(null, error);
}
