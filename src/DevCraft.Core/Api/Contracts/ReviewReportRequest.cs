namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A review agent's report (<c>POST /api/runs/{id}/review</c>, WI-145 R8): <c>Verdict</c> is <c>approved</c> or
/// <c>blocking</c>, <c>Commit</c> the full hash of the reviewed commit.
/// </summary>
public sealed record ReviewReportRequest(string? Verdict, string? Commit, string? Comment, string? Announce = null);
