namespace DevCraft.Core.Automation;

/// <summary>One process as the process table sees it. <see cref="SessionId"/> is the Unix session id (null on Windows).</summary>
public sealed record ProcessEntry(int Pid, int ParentPid, DateTime StartedAt, int? SessionId, int Uid);
