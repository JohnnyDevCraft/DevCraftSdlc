using DevCraft.Core.Automation;

namespace DevCraft.Core.ServiceControl;

/// <summary>SIGTERM, then SIGKILL. A forked child that never reached <c>exec</c> has SIGTERM blocked, so only the second one ends it.</summary>
public sealed class UnixLeftoverTerminator(IProcessTable table) : ILeftoverTerminator
{
    public bool RequestStop(int pid) => table.Signal(pid, UnixSignals.Terminate);

    public void Force(int pid) => table.Signal(pid, UnixSignals.Kill);
}
