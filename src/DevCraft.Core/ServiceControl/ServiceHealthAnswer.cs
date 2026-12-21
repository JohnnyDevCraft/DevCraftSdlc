namespace DevCraft.Core.ServiceControl;

/// <summary>What a running service says about itself: its version and the settings file it uses.</summary>
public sealed record ServiceHealthAnswer(string? Version, string? AppConfig);
