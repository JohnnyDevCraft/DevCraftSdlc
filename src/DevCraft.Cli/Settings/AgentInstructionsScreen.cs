using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > Desktop Agent Instructions (TASK-093, R8.5): the instructions text, the MCP <c>mcpServers</c> JSON and the
/// Codex TOML from <c>GET /api/agent-instructions</c>, each of which can be written to a file the operator names.
/// </summary>
public sealed class AgentInstructionsScreen(CliSession session)
{
    public const string WriteText = "Write instructions to a file";
    public const string WriteJson = "Write MCP JSON to a file";
    public const string WriteToml = "Write Codex TOML to a file";
    public const string Back = "Back";
    public const string CodexConfigPath = "~/.codex/config.toml";

    public void Run()
    {
        ApiResult<AgentInstructionsResponse> loaded = session.Call(ct => session.Client.GetAgentInstructionsAsync(ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return;
        }

        AgentInstructionsResponse instructions = loaded.Value;
        session.Console.WriteStatus("Paste this into your desktop AI app's custom instructions:");
        session.Console.WriteStatus(instructions.Text);
        List<string> choices = [WriteText];
        if (instructions.Mcp is { } mcp)
        {
            session.Console.WriteStatus($"MCP server: {mcp.Command} {string.Join(' ', mcp.Arguments)}");
            session.Console.WriteStatus("MCP JSON (Claude Desktop and other mcpServers clients):");
            session.Console.WriteStatus(mcp.Json);
            session.Console.WriteStatus("Codex TOML (~/.codex/config.toml):");
            session.Console.WriteStatus(mcp.CodexToml);
            choices.AddRange([WriteJson, WriteToml]);
        }

        choices.Add(Back);
        while (true)
        {
            string choice = session.Console.Select("Desktop agent instructions", choices);
            switch (choice)
            {
                case WriteText:
                    Write("instructions", instructions.Text, "");
                    break;
                case WriteJson when instructions.Mcp is not null:
                    Write("MCP JSON", instructions.Mcp.Json, "");
                    break;
                case WriteToml when instructions.Mcp is not null:
                    Write("Codex TOML", instructions.Mcp.CodexToml, CodexConfigPath);
                    break;
                default:
                    return;
            }
        }
    }

    private void Write(string what, string content, string suggested)
    {
        ValueEditResult answer = session.Console.EditValue($"Write the {what}", "File", suggested, required: true);
        string path = answer.Value.Trim().Trim('"', '\'');
        if (!answer.Saved || path.Length == 0)
        {
            session.Console.WriteStatus("Nothing was written.");
            return;
        }

        path = Path.GetFullPath(path.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..] : path);
        if (File.Exists(path) && !session.Confirm($"{path} already exists. Replace it?"))
        {
            session.Console.WriteStatus("The file was not changed.");
            return;
        }

        try
        {
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(path, content);
            session.Console.WriteStatus($"Wrote the {what} to {path}.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            session.Console.WriteStatus($"Could not write {path}: {exception.Message}");
        }
    }
}
