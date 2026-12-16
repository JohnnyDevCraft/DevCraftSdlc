namespace DevCraft.Core.Api.Contracts;

/// <summary>Answer of a Manager retry or resend (WI-151): how many records it changed.</summary>
public sealed record ManagerActionCountResponse(bool Ok, int Changed);
