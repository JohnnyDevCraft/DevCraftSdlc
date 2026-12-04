namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// The Work Item error the operator dismisses, named by its <c>lastErrorAt</c> exactly as the detail endpoint returned
/// it; null for an error raised before schema 7 (WI-4 R2.2).
/// </summary>
public sealed record DismissErrorRequest(DateTime? ErrorAt);
