namespace DevCraft.Core.Launching;

/// <summary>Finds the VS Code installs on the service's machine, on every call (WI-143 R1.7). Tests replace it with a script.</summary>
public interface IEditorDiscoverer
{
    IReadOnlyList<EditorInstall> Discover();
}
