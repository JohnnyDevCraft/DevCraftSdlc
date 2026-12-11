using DevCraft.Core.Automation;
using DevCraft.Core.Launching;

namespace DevCraft.Service.Tests;

/// <summary>A fixed platform and the catalog terminals a test says are installed (macOS Terminal by default), so launch tests run alike on every OS.</summary>
public sealed class ScriptedTerminalDiscovery : ITerminalDiscovery
{
    public TerminalPlatform Platform { get; set; } = TerminalPlatform.MacOS;

    public HashSet<string> Installed { get; } = new(StringComparer.OrdinalIgnoreCase) { "terminal" };

    public IReadOnlyList<(TerminalEntry Entry, bool Available)> Discover() =>
        TerminalCatalog.For(Platform).Select(e => (e, Installed.Contains(e.Id))).ToList();

    public void Reset()
    {
        Platform = TerminalPlatform.MacOS;
        Installed.Clear();
        Installed.Add("terminal");
    }
}
