using DevCraft.Core.Automation;

namespace DevCraft.Core.Launching;

/// <summary>The real terminal discovery: the catalog for this platform against the real file system and PATH.</summary>
public sealed class SystemTerminalDiscovery : ITerminalDiscovery
{
    public TerminalPlatform Platform => TerminalCommand.Current;

    public IReadOnlyList<(TerminalEntry Entry, bool Available)> Discover() => TerminalCatalog.Discover(Platform, TerminalProbe.System());
}
