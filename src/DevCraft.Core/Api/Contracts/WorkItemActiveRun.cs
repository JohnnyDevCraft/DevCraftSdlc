namespace DevCraft.Core.Api.Contracts;

public sealed record WorkItemActiveRun(Guid Id, string Kind, DateTime StartedAt, Guid? FeatureId, string? FeatureName);
