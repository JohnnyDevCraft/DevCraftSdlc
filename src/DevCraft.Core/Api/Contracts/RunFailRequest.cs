namespace DevCraft.Core.Api.Contracts;

public sealed record RunFailRequest(string? Reason, bool? AuthRequired = null);
