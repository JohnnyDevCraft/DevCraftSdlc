namespace DevCraft.Core.Scope;

/// <summary>Whether a launch directory is a tracked checkout of no project, one project, or several.</summary>
public enum ScopeKind
{
    None,
    One,
    Many,
}
