namespace DevCraft.Core.Announce;

/// <summary>The settings the announcer reads for each utterance, so a change applies without a restart (WI-140 R9.1).</summary>
public sealed record AnnouncerSettings(bool Enabled, int MaxConcurrentAgents, int ResolutionLimit);
