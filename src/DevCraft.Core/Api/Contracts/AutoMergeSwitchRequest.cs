namespace DevCraft.Core.Api.Contracts;

/// <summary>The body of both automatic merge switches; <see cref="Enabled"/> is required, so an empty body changes nothing.</summary>
public sealed record AutoMergeSwitchRequest(bool? Enabled);
