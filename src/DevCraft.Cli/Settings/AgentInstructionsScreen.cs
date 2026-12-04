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
    public const string AppendToFile = "Append to the end of the file";
    public const string ReplaceFile = "Replace the whole file";
    public const string LeaveFile = "Leave the file unchanged";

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
                    Write("Codex TOML", instructions.Mcp.CodexToml, CodexConfigPath, appendable: true);
                    break;
                default:
                    return;
            }
        }
    }

    private void Write(string what, string content, string suggested, bool appendable = false)
    {
        ValueEditResult answer = session.Console.EditValue($"Write the {what}", "File", suggested, required: true);
        string entered = answer.Value.Trim().Trim('"', '\'');
        if (!answer.Saved || entered.Length == 0)
        {
            session.Console.WriteStatus("Nothing was written.");
            return;
        }

        string path;
        try
        {
            path = Path.GetFullPath(entered.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + entered[1..] : entered);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            session.Console.WriteStatus($"{entered} is not a valid file path: {exception.Message}");
            return;
        }

        bool append = false;
        if (File.Exists(path))
        {
            string choice = appendable
                ? session.Console.Select($"{path} already exists.", [AppendToFile, ReplaceFile, LeaveFile])
                : session.Confirm($"{path} already exists. Replace it?") ? ReplaceFile : LeaveFile;
            if (choice == LeaveFile)
            {
                session.Console.WriteStatus("The file was not changed.");
                return;
            }

            append = choice == AppendToFile;
        }

        try
        {
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            if (append)
            {
                Append(path, what, content);
                return;
            }

            File.WriteAllText(path, content);
            session.Console.WriteStatus($"Wrote the {what} to {path}.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            session.Console.WriteStatus($"Could not write {path}: {exception.Message}");
        }
    }

    /// <summary>Adds the snippet after the file's own settings, unless its first line (the TOML table) is already there.</summary>
    private void Append(string path, string what, string content)
    {
        string existing = File.ReadAllText(path);
        string header = content.Trim().Split('\n')[0].Trim();
        if (existing.Split('\n').Any(line => line.Trim() == header))
        {
            session.Console.WriteStatus($"{path} already has {header}; the file was not changed. Edit that section by hand to update it.");
            return;
        }

        string separator = existing.Length == 0 ? "" : existing.EndsWith('\n') ? "\n" : "\n\n";
        File.AppendAllText(path, $"{separator}{content.TrimEnd()}\n");
        session.Console.WriteStatus($"Appended the {what} to {path}.");
    }
}
