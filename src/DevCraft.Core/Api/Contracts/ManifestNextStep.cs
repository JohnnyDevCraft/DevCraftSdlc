using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// The Feature's next step as the scheduler's rules see it (WI-140 R3.2, R3.3). It never authorizes or promises a launch:
/// agent slots and working copies are decided at launch, as <see cref="Note"/> says.
/// </summary>
public sealed record ManifestNextStep(
    FeatureStatus? Stage,
    string? AgentName,
    Guid? AgentId,
    bool AgentGated,
    bool AgentAvailable,
    ManifestNextStepDisposition Disposition,
    string Note)
{
    public const string InformationalNote = "Informational only; agent slots and working copies are decided at launch.";
}
