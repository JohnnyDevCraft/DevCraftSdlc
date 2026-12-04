using System.Text.Json;

namespace DevCraft.Cli.Agents;

/// <summary>
/// The JSON a headless agent returned, or why there is none. <see cref="ChangedPaths"/> lists files the agent changed
/// although it was told not to; they are reported, never reverted.
/// </summary>
public sealed record HeadlessAgentResult(bool Ok, JsonElement? Json, string? Error, IReadOnlyList<string> ChangedPaths);
