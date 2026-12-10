using DevCraft.Core.Automation;

namespace DevCraft.Core.Api.Contracts;

/// <summary>The Work Init report; <c>Announce</c> is the optional spoken summary of the outcome (WI-140 R1.1).</summary>
public sealed record WorkInitRequest(
    string? Dossier,
    string? Description,
    string? ReproSteps,
    string? AcceptanceCriteria,
    List<WorkInitProject>? Projects,
    List<WorkInitFeature>? Features,
    string? Announce = null);
