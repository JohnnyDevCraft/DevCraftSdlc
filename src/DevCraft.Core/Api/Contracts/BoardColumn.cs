using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record BoardColumn(FeatureStatus Status, IReadOnlyList<FeatureCard> Cards);
