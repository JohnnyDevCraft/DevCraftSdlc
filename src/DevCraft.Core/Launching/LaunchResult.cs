namespace DevCraft.Core.Launching;

/// <summary>Whether a detached launch started, and what to tell the operator.</summary>
public sealed record LaunchResult(bool Launched, string Message);
