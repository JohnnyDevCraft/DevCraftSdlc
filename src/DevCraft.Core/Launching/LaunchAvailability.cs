namespace DevCraft.Core.Launching;

/// <summary>Whether Open in VS Code or Open in Terminal can be used now, the app it would use, and why not (WI-143 R2.3).</summary>
public sealed record LaunchAvailability(bool Enabled, string? App, string? Reason);
