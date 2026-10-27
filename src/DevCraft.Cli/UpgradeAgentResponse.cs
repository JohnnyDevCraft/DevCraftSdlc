namespace DevCraft.Cli;

public sealed record UpgradeAgentResponse(
    bool Success,
    string Summary,
    IReadOnlyList<LegacyFeatureDescription> Features);
