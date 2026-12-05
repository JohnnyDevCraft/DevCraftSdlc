namespace DevCraft.Core.Logging;

/// <summary>
/// Adds a secret learned while the service runs (for example a rotated Manager refresh token) to the values the service
/// log masks (R15). Registered values stay masked for the life of the process.
/// </summary>
public interface ILogSecretRegistry
{
    void Register(string secret);
}
