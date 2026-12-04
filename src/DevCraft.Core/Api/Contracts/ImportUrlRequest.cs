using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record ImportUrlRequest(WorkItemSystem? System, string? Url, Guid AgentSystemId, Guid ModelId, Guid? ThinkingLevelId);
