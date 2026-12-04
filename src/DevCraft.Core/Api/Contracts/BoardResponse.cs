namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/board</c>: one column per status, plus the last loop report.</summary>
public sealed record BoardResponse(IReadOnlyList<BoardColumn> Columns, BoardReport? Report);
