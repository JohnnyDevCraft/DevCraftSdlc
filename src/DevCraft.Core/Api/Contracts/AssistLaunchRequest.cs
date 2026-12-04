namespace DevCraft.Core.Api.Contracts;

public sealed record AssistLaunchRequest(
    string? TargetType, Guid? TargetId, string? AgentSystem, string? Model, string? ThinkingLevel, string? Question);
