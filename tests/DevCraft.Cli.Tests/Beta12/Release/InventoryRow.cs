namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>One row of a parity table in <c>docs/parity-inventory.md</c>.</summary>
internal sealed record InventoryRow(
    string Section,
    string Control,
    IReadOnlyList<ApiEndpoint> Endpoints,
    string CliEquivalent,
    IReadOnlyList<string> Tests,
    string Status);
