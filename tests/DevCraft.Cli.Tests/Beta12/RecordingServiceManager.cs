using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>An OS service manager that records the verbs it is asked for and never touches the system.</summary>
internal sealed class RecordingServiceManager : IServiceManager
{
    public List<string> Calls { get; } = [];

    public ServiceState State { get; set; } = ServiceState.Running;

    public ServiceResult Install()
    {
        Calls.Add("install");
        State = ServiceState.Stopped;
        return ServiceResult.Success;
    }

    public ServiceResult Uninstall()
    {
        Calls.Add("uninstall");
        State = ServiceState.NotInstalled;
        return ServiceResult.Success;
    }

    public ServiceResult Start()
    {
        Calls.Add("start");
        State = ServiceState.Running;
        return ServiceResult.Success;
    }

    public ServiceResult Stop()
    {
        Calls.Add("stop");
        State = ServiceState.Stopped;
        return ServiceResult.Success;
    }

    public ServiceStatus Status()
    {
        Calls.Add("status");
        return new ServiceStatus(State);
    }
}
