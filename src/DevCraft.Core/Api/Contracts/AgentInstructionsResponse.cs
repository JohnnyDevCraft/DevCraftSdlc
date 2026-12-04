namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/agent-instructions</c>: the desktop instructions text (the MCP launch details are not needed by the CLI).</summary>
public sealed record AgentInstructionsResponse(string Text);
