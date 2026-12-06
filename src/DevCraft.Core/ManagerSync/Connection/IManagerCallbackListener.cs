namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// The short-lived loopback listener for the sign-in callback (TASK-072, D3). It listens on <c>127.0.0.1</c> only while
/// a sign-in is pending and stops after the matching callback, or when the registration's lifetime runs out.
/// </summary>
public interface IManagerCallbackListener
{
    bool IsListening { get; }

    /// <summary>
    /// Starts listening for <paramref name="registration"/>, replacing any earlier pending sign-in. The port is bound before
    /// this returns, so a callback that arrives immediately after the browser opens is served. Throws
    /// <see cref="ManagerCallbackPortInUseException"/> when the port is taken.
    /// </summary>
    Task StartAsync(ManagerCallbackRegistration registration, CancellationToken cancellationToken);

    Task StopAsync();
}
