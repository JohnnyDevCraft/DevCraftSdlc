namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// <c>POST /api/situation/summarize</c>: 202 with the run id and source count, or 200 with <see cref="Nothing"/> when no
/// eligible record exists.
/// </summary>
public sealed record SummarizeResponse(Guid? RunId, string? Level, int Sources, bool Nothing);
