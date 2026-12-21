namespace DevCraft.Core.ServiceControl;

/// <summary>Sends the API stop only when the service on the port reports this install's settings file (WI-160 D5).</summary>
public sealed class OwnServiceGracefulStop(ServicePaths paths, IServiceHealth health, IGracefulStop stop) : IGracefulStop
{
    public bool Request() =>
        health.Read(paths.ApiPort) is { AppConfig: { } appConfig } && LinkedPath.Same(appConfig, paths.AppConfigPath) && stop.Request();
}
