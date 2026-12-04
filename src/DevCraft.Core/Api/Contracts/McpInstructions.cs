namespace DevCraft.Core.Api.Contracts;

/// <summary>How a desktop AI app starts the DevCraft MCP server: command, arguments, mcpServers JSON and Codex TOML.</summary>
public sealed record McpInstructions(string Command, List<string> Arguments, string Json, string CodexToml);
