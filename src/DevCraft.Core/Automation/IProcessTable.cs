namespace DevCraft.Core.Automation;

/// <summary>
/// Reads and signals operating-system processes (Spec R5.2). Every native call DevCraft makes about agent sessions goes
/// through this seam, so the lifecycle tests run against a fake on every platform.
/// </summary>
public interface IProcessTable
{
    /// <summary>The user id the service runs as (0 on Windows).</summary>
    int CurrentUid { get; }

    /// <summary>Every live process (zombies excluded).</summary>
    IReadOnlyList<ProcessEntry> List();

    /// <summary>One live process, or null when it does not exist (or is a zombie).</summary>
    ProcessEntry? Get(int pid);

    /// <summary>The process's <c>DEVCRAFT_RUN_ID</c> environment value, or null when absent or unreadable.</summary>
    string? RunIdOf(int pid);

    /// <summary>The process's command line, or null when unreadable.</summary>
    string? CommandLine(int pid);

    /// <summary>Sends a signal; false when it failed (gone, or not permitted). Never throws.</summary>
    bool Signal(int pid, int signal);
}
