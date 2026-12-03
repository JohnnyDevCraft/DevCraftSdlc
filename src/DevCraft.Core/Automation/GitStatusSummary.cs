namespace DevCraft.Core.Automation;

/// <summary>
/// A working copy's live state from one <c>git status</c> call. <see cref="Branch"/> is null when HEAD is detached;
/// <see cref="Ahead"/> and <see cref="Behind"/> are measured against the upstream as of the last fetch.
/// </summary>
public sealed record GitStatusSummary(string? Branch, bool Detached, string? Upstream, int Ahead, int Behind, int DirtyCount);
