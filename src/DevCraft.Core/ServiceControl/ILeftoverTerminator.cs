namespace DevCraft.Core.ServiceControl;

/// <summary>Ends one process, never its children: an agent's <c>mcp</c> server may be one of them (WI-160 R3).</summary>
public interface ILeftoverTerminator
{
    /// <summary>Asks the process to stop; false when it could not be asked, so there is nothing to wait for.</summary>
    bool RequestStop(int pid);

    /// <summary>Ends the process at once; the caller checks that it is gone.</summary>
    void Force(int pid);
}
