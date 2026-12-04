using DevCraft.Core.Automation;

namespace DevCraft.Core.Api.Contracts;

public sealed record WorkInitRequest(
    string? Dossier,
    string? Description,
    string? ReproSteps,
    string? AcceptanceCriteria,
    List<WorkInitProject>? Projects,
    List<WorkInitFeature>? Features);
