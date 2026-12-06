namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The outcome of resolving a Manager's OAuth client: the endpoints, or a plain reason they cannot be used.</summary>
public sealed record ManagerDiscoveryCheck(ManagerOAuthEndpoints? Endpoints, string? Error)
{
    public bool Ok => Error is null;

    public static ManagerDiscoveryCheck Accept(ManagerOAuthEndpoints endpoints) => new(endpoints, null);

    public static ManagerDiscoveryCheck Refuse(string error) => new(null, error);
}
