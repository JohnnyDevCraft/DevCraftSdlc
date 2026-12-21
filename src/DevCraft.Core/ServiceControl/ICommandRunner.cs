namespace DevCraft.Core.ServiceControl;

public interface ICommandRunner
{
    CommandResult Run(string fileName, params string[] arguments);

    int StartDetached(string fileName, string workingDirectory);

    bool IsAlive(int processId);

    void Kill(int processId);
}
