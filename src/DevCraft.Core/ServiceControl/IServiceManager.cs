namespace DevCraft.Core.ServiceControl;

/// <summary>Installs, removes, starts and stops the per-user DevCraft service without elevation (RT-4, RT-5, RT-6).</summary>
public interface IServiceManager
{
    ServiceResult Install();

    ServiceResult Uninstall();

    ServiceResult Start();

    ServiceResult Stop();

    ServiceStatus Status();
}
