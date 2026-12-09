namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A text field of the manifest (WI-132 R1.4): inline when it is short enough, otherwise a required reference. A field
/// is never clipped or dropped without one.
/// </summary>
public sealed record TextField(string? Value, ResourceReference? Reference = null);
