namespace DevCraft.Core.ServiceControl;

/// <summary>The registered service as <see cref="ServiceStopSequence"/> sees it, on every platform.</summary>
public interface IServiceJob
{
    /// <summary>Null when nothing is registered.</summary>
    ServiceRegistration? Read();

    /// <summary>Asks the service manager to stop it; returns the reason when it refused.</summary>
    string? RequestStop(ServiceRegistration registration);

    /// <summary>Whether the service manager still holds the job, and could start it again.</summary>
    bool IsLoaded();
}
