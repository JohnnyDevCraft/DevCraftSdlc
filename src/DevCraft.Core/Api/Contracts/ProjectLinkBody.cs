namespace DevCraft.Core.Api.Contracts;

public sealed record ProjectLinkBody(Guid ProjectId, bool Writes, bool Confirm = false);
