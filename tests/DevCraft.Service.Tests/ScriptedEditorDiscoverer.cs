using DevCraft.Core.Launching;

namespace DevCraft.Service.Tests;

/// <summary>The VS Code installs a test says exist; one stable install by default. Changes between calls are what a rescan sees.</summary>
public sealed class ScriptedEditorDiscoverer : IEditorDiscoverer
{
    public static readonly EditorInstall Stable =
        new("vscode:/Applications/Visual Studio Code.app", "Visual Studio Code", "/Applications/Visual Studio Code.app", "Visual Studio Code");

    public List<EditorInstall> Installs { get; set; } = [Stable];

    public int Calls { get; private set; }

    public IReadOnlyList<EditorInstall> Discover()
    {
        Calls++;
        return [.. Installs];
    }

    public void Reset()
    {
        Installs = [Stable];
    }
}
