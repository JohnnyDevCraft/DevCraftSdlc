namespace DevCraft.Core.ServiceControl;

/// <summary>Asks the running service to stop itself, so it stops its agent sessions first (Spec R6.1, TASK-064).</summary>
public interface IGracefulStop
{
    /// <summary>True when the service accepted the request; the caller still waits for the process to exit.</summary>
    bool Request();
}
