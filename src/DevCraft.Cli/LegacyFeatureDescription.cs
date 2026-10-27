namespace DevCraft.Cli;

// What the upgrade agent reports about one legacy feature folder.
public sealed record LegacyFeatureDescription(
    string LegacyFolder,
    string? Name,
    string? ShortDescription,
    string? Status,
    string? WorkItemId,
    string? ExternalReference);
