namespace DevCraft.Core.Api.Contracts;

/// <summary>The body of <c>PUT /api/agent-systems/{id}</c>: the fields the service replaces.</summary>
public sealed record AgentSystemUpdateRequest(
    string Name,
    string Executable,
    string Arguments,
    string InteractiveArguments,
    string ModelArg,
    string ThinkingLevelArg,
    bool Active);
