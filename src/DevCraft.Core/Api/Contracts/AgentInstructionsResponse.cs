namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/agent-instructions</c>: the Desktop Agent Instructions text and the MCP configuration.</summary>
public sealed record AgentInstructionsResponse(string Text, McpInstructions? Mcp);
