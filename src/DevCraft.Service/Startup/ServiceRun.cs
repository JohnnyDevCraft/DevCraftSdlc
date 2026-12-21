using Microsoft.AspNetCore.Connections;

namespace DevCraft.Service;

/// <summary>
/// Runs the host. The port can still be taken between the check and the bind; that gives the same message and exit code as
/// the check (WI-160 R15). Every other failure passes through unchanged.
/// </summary>
public static class ServiceRun
{
    public static int Run(Action run, PortHeldReport portHeld)
    {
        try
        {
            run();
            return 0;
        }
        catch (IOException exception) when (exception.InnerException is AddressInUseException)
        {
            return portHeld.Write();
        }
    }
}
