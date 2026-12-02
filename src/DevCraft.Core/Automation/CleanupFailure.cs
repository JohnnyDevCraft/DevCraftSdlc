namespace DevCraft.Core.Automation;

/// <summary>A copy that could not be recycled this pass; <see cref="Changed"/> is true when it just became Failed.</summary>
public sealed record CleanupFailure(string Path, string Reason, bool Changed);
