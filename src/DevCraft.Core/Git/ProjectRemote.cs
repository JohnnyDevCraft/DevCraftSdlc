namespace DevCraft.Core.Git;

/// <summary>Another Project's name and stored remote, so a refresh can report a duplicate (WI-151 R3, D1).</summary>
public sealed record ProjectRemote(string Name, string RemoteRepoUrl);
