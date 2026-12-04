namespace DevCraft.Core.Api.Contracts;

/// <summary>Reset Repository. <paramref name="ExpectedFeatureIds"/> are the holders the operator saw in the preview.</summary>
public sealed record RepoResetRequest(bool Confirmed, Guid[]? ExpectedFeatureIds = null);
