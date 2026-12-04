namespace DevCraft.Core.Api.Contracts;

public sealed record WorkItemInitFailure(Guid RunId, bool AuthRequired, bool Interactive);
