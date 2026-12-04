using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record FeatureMoveRequest(FeatureStatus? Target, bool Confirmed);
