namespace DevCraft.Core.ManagerSync;

/// <summary>Whether a plain-HTTP loopback Manager origin is accepted (integration tests against a local Manager only).</summary>
public enum ManagerLoopbackHttp
{
    Refused,
    Allowed,
}
