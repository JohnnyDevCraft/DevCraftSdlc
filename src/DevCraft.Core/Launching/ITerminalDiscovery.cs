using DevCraft.Core.Automation;

namespace DevCraft.Core.Launching;

/// <summary>The platform and the terminals installed on it, read on every call (WI-143). Tests replace it with a script.</summary>
public interface ITerminalDiscovery
{
    TerminalPlatform Platform { get; }

    IReadOnlyList<(TerminalEntry Entry, bool Available)> Discover();
}
