namespace DevCraft.Core.Api.Contracts;

/// <summary>The loop's last tick: when it ran, the dirty copies it found and its errors.</summary>
public sealed record BoardReport(DateTime At, IReadOnlyList<string> DirtyCopies, IReadOnlyList<string> Errors);
