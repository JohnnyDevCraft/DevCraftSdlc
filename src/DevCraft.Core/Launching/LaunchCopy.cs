namespace DevCraft.Core.Launching;

/// <summary>A working copy a Feature can open (WI-143 R2.2): the Feature's own copy first, then its Work Item's other held copies in the group.</summary>
public sealed record LaunchCopy(Guid RepoId, string Project, string Path, bool Own, bool Exists);
